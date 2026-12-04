using FluentValidation;
using FluentValidation.Results;
using HMS.Modules.Documents.Application;
using HMS.Modules.Documents.Contracts;
using HMS.Shared.Infrastructure;
using HMS.Shared.Kernel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Logging;

namespace HMS.Modules.Documents.Endpoints;

/// <summary>
/// The Documents module's HTTP surface — a generic, cross-module document repository keyed
/// by owner type + owner id (US-1 through US-8; see
/// docs/modules/Documents/DocumentManagement.md). Unlike every other module's controller in
/// this codebase, this one requires authentication and derives a real
/// <see cref="DocumentActor"/> from the caller's JWT claims rather than passing
/// <c>actorId: null</c> — Documents aggregates the most sensitive artifact of every other
/// module in one place, so RBAC could not be deferred the way it has been elsewhere (US-2).
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/documents")]
public class DocumentsController : ControllerBase
{
    // A patient's documents are part of the patient record, so Patient Management's own
    // permissions open them too (ADR-130) — e.g. a Receptionist attaching an ID proof or
    // opening a visit's prescription, without the hospital-wide Documents repository that
    // records-compliance unlocks. GetActor narrows such callers to Patient documents.
    private const string RecordsView = "records-compliance.view";
    private const string RecordsCreate = "records-compliance.create";
    private const string RecordsDelete = "records-compliance.delete";
    private const string PatientView = "patient-management.view";
    private const string PatientDelete = "patient-management.delete";

    private static readonly IReadOnlySet<DocumentOwnerType> PatientOnly = new HashSet<DocumentOwnerType> { DocumentOwnerType.Patient };

    private readonly IDocumentService _documentService;
    private readonly IValidator<UploadDocumentRequest> _uploadValidator;
    private readonly ILogger<DocumentsController> _logger;

    public DocumentsController(
        IDocumentService documentService,
        IValidator<UploadDocumentRequest> uploadValidator,
        ILogger<DocumentsController> logger)
    {
        _documentService = documentService;
        _uploadValidator = uploadValidator;
        _logger = logger;
    }

    /// <summary>Uploads a file and attaches it to a specific owner record (US-1).</summary>
    /// <response code="201">The document was uploaded and queued for a virus scan.</response>
    /// <response code="400">The request or file failed validation.</response>
    /// <response code="403">The caller may not upload documents for this owner type.</response>
    /// <response code="404">No record of the given owner type/id was found.</response>
    // clinical-care.edit lets a doctor attach the scanned consultation form, prescription or an
    // earlier consultation sheet from the OPD consultation (ADR-177). Like patient-management,
    // it gives no records-compliance.create, so GetActor scopes the caller to Patient documents.
    [RequireAnyPermission(RecordsCreate, "patient-management.create", "patient-management.edit", "clinical-care.edit")]
    [EnableRateLimiting(RateLimitingPolicyNames.Write)]
    [HttpPost]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> Upload(IFormFile file, [FromForm] UploadDocumentRequest request, CancellationToken cancellationToken)
    {
        var validation = await _uploadValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return BadRequest(BuildValidationError(validation));
        }

        if (file is null || file.Length == 0)
        {
            return BadRequest(BuildFileRequiredError());
        }

        await using var stream = file.OpenReadStream();
        var actor = GetActor(RecordsCreate);
        var result = await _documentService.UploadAsync(request, stream, file.FileName, file.ContentType, file.Length, actor, cancellationToken);

        if (!result.IsSuccess)
        {
            return MapFailure(result.ErrorCode!, result.Error!);
        }

        _logger.LogInformation("POST /api/v1/documents succeeded for document {DocumentId} (actor {UserId})", result.Value!.Id, actor.UserId);

        return CreatedAtAction(nameof(GetById), new { id = result.Value!.Id }, Envelope(result.Value));
    }

    /// <summary>Lists documents with paging, filtering, and search (US-3).</summary>
    /// <response code="200">A page of documents visible to the caller.</response>
    [RequireAnyPermission(RecordsView, PatientView)]
    [HttpGet]
    public async Task<IActionResult> GetPaged([FromQuery] DocumentListQuery query, CancellationToken cancellationToken)
    {
        var paged = await _documentService.GetPagedAsync(query, GetActor(RecordsView), cancellationToken);

        var meta = new PaginationMeta
        {
            Page = paged.Page,
            PageSize = paged.PageSize,
            TotalCount = paged.TotalCount,
            TotalPages = paged.TotalPages,
        };

        return Ok(new ApiResponse<IReadOnlyList<DocumentResponse>> { Data = paged.Items, Meta = meta });
    }

    /// <summary>Server-side KPI aggregate — total, uploaded today, archived, storage used (US-7).</summary>
    /// <response code="200">The current repository-wide summary.</response>
    [RequirePermission("records-compliance.view")]
    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary(CancellationToken cancellationToken)
    {
        var result = await _documentService.GetSummaryAsync(GetActor(), cancellationToken);
        return Ok(new ApiResponse<DocumentSummaryResponse> { Data = result.Value });
    }

    /// <summary>Gets a single document's metadata by id.</summary>
    /// <response code="200">The document was found and is visible to the caller.</response>
    /// <response code="404">No document was found, or it exists but the caller can't see it.</response>
    [RequireAnyPermission(RecordsView, PatientView)]
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await _documentService.GetByIdAsync(id, GetActor(RecordsView), cancellationToken);
        return result.IsSuccess ? Ok(Envelope(result.Value)) : MapFailure(result.ErrorCode!, result.Error!);
    }

    /// <summary>
    /// Streams a document's bytes after the same access check as every other read (US-4).
    /// This is the <em>only</em> way to retrieve a document's content — it is never served via
    /// static file middleware (see docs/modules/Documents/DocumentManagement.md's security
    /// review).
    /// </summary>
    /// <response code="200">The file content.</response>
    /// <response code="404">No document was found, or it exists but the caller can't see it.</response>
    /// <response code="409">The document exists but its content isn't available yet (still
    /// being scanned, or quarantined).</response>
    [RequireAnyPermission(RecordsView, PatientView)]
    [HttpGet("{id:guid}/content")]
    public async Task<IActionResult> GetContent(Guid id, CancellationToken cancellationToken)
    {
        var actor = GetActor(RecordsView);
        var result = await _documentService.GetContentAsync(id, actor, cancellationToken);
        if (!result.IsSuccess)
        {
            return MapFailure(result.ErrorCode!, result.Error!);
        }

        _logger.LogInformation("GET /api/v1/documents/{DocumentId}/content served to {UserId}", id, actor.UserId);

        var content = result.Value!;
        return File(content.Content, content.ContentType, content.FileName, enableRangeProcessing: true);
    }

    /// <summary>Archives a document — hidden from active searches, not deleted (US-5, idempotent).</summary>
    /// <response code="200">The document is archived.</response>
    /// <response code="403">The caller may not archive documents for this owner type.</response>
    /// <response code="404">No document was found, or it exists but the caller can't see it.</response>
    [RequirePermission("records-compliance.edit")]
    [HttpPatch("{id:guid}/archive")]
    public async Task<IActionResult> Archive(Guid id, CancellationToken cancellationToken)
    {
        var result = await _documentService.ArchiveAsync(id, GetActor(), cancellationToken);
        return result.IsSuccess ? Ok(Envelope(result.Value)) : MapFailure(result.ErrorCode!, result.Error!);
    }

    /// <summary>Soft-deletes a document — the row and its file on disk are retained for audit
    /// purposes, only <c>IsDeleted</c> is set (US-6).</summary>
    /// <response code="204">The document was soft-deleted.</response>
    /// <response code="403">The caller may not delete documents for this owner type.</response>
    /// <response code="404">No document was found, or it exists but the caller can't see it.</response>
    // clinical-care.edit lets a doctor remove a wrong scan they uploaded from the OPD
    // consultation (ADR-178). Without either delete permission, the caller is held to their own
    // uploads, and (lacking records-compliance.delete) to Patient documents.
    [RequireAnyPermission(RecordsDelete, PatientDelete, "clinical-care.edit")]
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var ownUploadsOnly = !User.HasPermission(RecordsDelete) && !User.HasPermission(PatientDelete);
        var actor = GetActor(RecordsDelete) with { OwnUploadsOnly = ownUploadsOnly };
        var result = await _documentService.DeleteAsync(id, actor, cancellationToken);
        return result.IsSuccess ? NoContent() : MapFailure(result.ErrorCode!, result.Error!);
    }

    /// <summary>Lists the RAG chunks indexing produced for a document, in order — for checking
    /// what search will see. The embedding vector itself isn't returned.</summary>
    /// <response code="200">The document's chunks (empty if it isn't indexed).</response>
    /// <response code="404">No document was found, or it exists but the caller can't see it.</response>
    [RequirePermission("records-compliance.view")]
    [HttpGet("{id:guid}/chunks")]
    public async Task<IActionResult> GetChunks(Guid id, CancellationToken cancellationToken)
    {
        var result = await _documentService.GetChunksAsync(id, GetActor(), cancellationToken);
        return result.IsSuccess
            ? Ok(new ApiResponse<IReadOnlyList<DocumentChunkResponse>> { Data = result.Value })
            : MapFailure(result.ErrorCode!, result.Error!);
    }

    /// <summary>Re-extracts and re-chunks one document now, replacing its chunks.</summary>
    /// <response code="200">Indexing ran; SkipReason says why if it produced no chunks.</response>
    /// <response code="403">The caller may not modify documents for this owner type.</response>
    /// <response code="404">No document was found.</response>
    [RequirePermission("records-compliance.edit")]
    [EnableRateLimiting(RateLimitingPolicyNames.Write)]
    [HttpPost("{id:guid}/reindex")]
    public async Task<IActionResult> Reindex(Guid id, CancellationToken cancellationToken)
    {
        var result = await _documentService.ReindexAsync(id, GetActor(), cancellationToken);
        return result.IsSuccess
            ? Ok(new ApiResponse<DocumentIndexResponse> { Data = result.Value })
            : MapFailure(result.ErrorCode!, result.Error!);
    }

    /// <summary>Indexes one batch of Available documents that have no chunks yet (uploads from
    /// before indexing existed). Repeat with the returned NextCreatedAfter until it's null.</summary>
    /// <response code="200">The batch ran.</response>
    /// <response code="403">The caller isn't an administrator.</response>
    [RequirePermission("records-compliance.edit")]
    [EnableRateLimiting(RateLimitingPolicyNames.Write)]
    [HttpPost("index/backfill")]
    public async Task<IActionResult> BackfillIndex([FromQuery] DateTime? createdAfter, [FromQuery] int limit = 100, CancellationToken cancellationToken = default)
    {
        var result = await _documentService.BackfillIndexAsync(createdAfter, limit, GetActor(), cancellationToken);
        return result.IsSuccess
            ? Ok(new ApiResponse<DocumentIndexBackfillResponse> { Data = result.Value })
            : MapFailure(result.ErrorCode!, result.Error!);
    }

    /// <summary>Embeds one batch of chunks that have no embedding yet (or one from a
    /// different model). Repeat while MoreRemaining is true.</summary>
    /// <response code="200">The batch ran.</response>
    /// <response code="403">The caller isn't an administrator.</response>
    /// <response code="502">The embedding service call failed.</response>
    /// <response code="503">Embeddings aren't configured.</response>
    [RequirePermission("records-compliance.edit")]
    [EnableRateLimiting(RateLimitingPolicyNames.Write)]
    [HttpPost("index/embed")]
    public async Task<IActionResult> BackfillEmbeddings([FromQuery] int limit = 100, CancellationToken cancellationToken = default)
    {
        var result = await _documentService.BackfillEmbeddingsAsync(limit, GetActor(), cancellationToken);
        return result.IsSuccess
            ? Ok(new ApiResponse<DocumentEmbedBackfillResponse> { Data = result.Value })
            : MapFailure(result.ErrorCode!, result.Error!);
    }

    /// <summary>Semantic search over indexed document text — the chunks closest in meaning
    /// to <paramref name="q"/>, limited to documents the caller may read. Optionally scoped to
    /// one owner (e.g. ownerType=Patient&amp;ownerId=...).</summary>
    /// <response code="200">Matching chunks, most similar first.</response>
    /// <response code="400">The query is empty.</response>
    /// <response code="502">The embedding service call failed.</response>
    /// <response code="503">Embeddings aren't configured.</response>
    [RequirePermission("records-compliance.view")]
    [HttpGet("search")]
    public async Task<IActionResult> Search([FromQuery] string q, [FromQuery] DocumentOwnerType? ownerType, [FromQuery] Guid? ownerId, [FromQuery] int limit = 10, CancellationToken cancellationToken = default)
    {
        var result = await _documentService.SearchAsync(q, ownerType, ownerId, limit, GetActor(), cancellationToken);
        return result.IsSuccess
            ? Ok(new ApiResponse<IReadOnlyList<DocumentSearchHitResponse>> { Data = result.Value })
            : MapFailure(result.ErrorCode!, result.Error!);
    }

    /// <summary>Reads the authenticated caller's identity off the validated JWT (US-2) — see
    /// DocumentActor's remarks for why "LoginType," not the freeform "RoleName," is the claim
    /// used to drive access decisions.
    ///
    /// <paramref name="recordsPermission"/> is set on the actions a patient-management
    /// permission also opens (ADR-130). A caller without that records-compliance permission
    /// got in through patient-management, so the actor is scoped to Patient documents only.
    /// </summary>
    private DocumentActor GetActor(string? recordsPermission = null)
    {
        var userId = Guid.TryParse(User.FindFirst("UserId")?.Value, out var parsed) ? parsed : (Guid?)null;
        var loginType = User.FindFirst("LoginType")?.Value;
        var scope = recordsPermission is not null && !User.HasPermission(recordsPermission) ? PatientOnly : null;
        return new DocumentActor(userId, loginType, scope);
    }

    private static ApiResponse<DocumentResponse> Envelope(DocumentResponse? data) => new() { Data = data };

    private ApiErrorResponse BuildFileRequiredError() => new()
    {
        ErrorCode = "VALIDATION.FAILED",
        Message = "A file is required.",
        CorrelationId = HttpContext.GetCorrelationId(),
        Timestamp = DateTime.UtcNow,
    };

    private IActionResult MapFailure(string errorCode, string message)
    {
        var status = errorCode switch
        {
            DocumentErrorCodes.NotFound => StatusCodes.Status404NotFound,
            DocumentErrorCodes.OwnerNotFound => StatusCodes.Status404NotFound,
            DocumentErrorCodes.Forbidden => StatusCodes.Status403Forbidden,
            DocumentErrorCodes.NotAvailable => StatusCodes.Status409Conflict,
            DocumentErrorCodes.InvalidFile => StatusCodes.Status400BadRequest,
            DocumentErrorCodes.EmbeddingsNotConfigured => StatusCodes.Status503ServiceUnavailable,
            DocumentErrorCodes.EmbeddingFailed => StatusCodes.Status502BadGateway,
            _ => StatusCodes.Status400BadRequest,
        };

        var error = new ApiErrorResponse
        {
            ErrorCode = errorCode,
            Message = message,
            CorrelationId = HttpContext.GetCorrelationId(),
            Timestamp = DateTime.UtcNow,
        };

        return StatusCode(status, error);
    }

    private ApiErrorResponse BuildValidationError(ValidationResult validation) => new()
    {
        ErrorCode = "VALIDATION.FAILED",
        Message = "One or more validation errors occurred.",
        ValidationErrors = validation.Errors
            .Select(e => new ValidationErrorItem { Field = e.PropertyName, Message = e.ErrorMessage })
            .ToList(),
        CorrelationId = HttpContext.GetCorrelationId(),
        Timestamp = DateTime.UtcNow,
    };
}

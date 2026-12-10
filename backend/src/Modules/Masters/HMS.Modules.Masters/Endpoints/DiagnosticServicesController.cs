using FluentValidation;
using FluentValidation.Results;
using HMS.Modules.Masters.Application;
using HMS.Modules.Masters.Contracts;
using HMS.Shared.Infrastructure;
using HMS.Shared.Kernel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace HMS.Modules.Masters.Endpoints;

/// <summary>
/// Diagnostic Service master CRUD — billable laboratory/radiology tests (e.g. "Complete Blood
/// Count"), the normalized replacement for the Laboratory/Radiology half of the old flat
/// DiagnosticTest. Procedure-type billing stays on DiagnosticTestsController. Mirrors
/// DiagnosticTestsController's shape, under the "diagnostics.*" permission key.
/// </summary>
[ApiController]
[Route("api/v1/masters/diagnostic-services")]
public class DiagnosticServicesController : ControllerBase
{
    private readonly IDiagnosticServiceService _service;
    private readonly IValidator<CreateDiagnosticServiceRequest> _createValidator;
    private readonly IValidator<UpdateDiagnosticServiceRequest> _updateValidator;

    public DiagnosticServicesController(
        IDiagnosticServiceService service,
        IValidator<CreateDiagnosticServiceRequest> createValidator,
        IValidator<UpdateDiagnosticServiceRequest> updateValidator)
    {
        _service = service;
        _createValidator = createValidator;
        _updateValidator = updateValidator;
    }

    /// <summary>Creates a new diagnostic service.</summary>
    /// <response code="201">The diagnostic service was created.</response>
    /// <response code="400">The request failed validation, the code is already in use, or the category/provider reference is invalid.</response>
    [Authorize]
    [RequirePermission("diagnostics.create")]
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateDiagnosticServiceRequest request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(BuildRequestRequiredError());
        }

        var validation = await _createValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return BadRequest(BuildValidationError(validation));
        }

        var result = await _service.CreateAsync(request, actorId: User.GetUserId(), cancellationToken);
        return !result.IsSuccess
            ? MapFailure(result.ErrorCode!, result.Error!)
            : CreatedAtAction(nameof(GetById), new { id = result.Value!.Id }, Envelope(result.Value));
    }

    /// <summary>Lists diagnostic services with paging, search, sorting, and category/service-type/outsourced/active-status filtering.</summary>
    /// <response code="200">A page of diagnostic services.</response>
    [Authorize]
    // ADR-235: billing and the OP Report read these lists too, so "Open billing and bills" is enough to read them.
    [RequireAnyPermission("diagnostics.view", "finance-billing.view")]
    [HttpGet]
    public async Task<IActionResult> GetPaged([FromQuery] DiagnosticServiceListQuery query, CancellationToken cancellationToken)
    {
        var paged = await _service.GetPagedAsync(query, cancellationToken);
        var meta = new PaginationMeta { Page = paged.Page, PageSize = paged.PageSize, TotalCount = paged.TotalCount, TotalPages = paged.TotalPages };

        return Ok(new ApiResponse<IReadOnlyList<DiagnosticServiceResponse>> { Data = paged.Items, Meta = meta });
    }

    /// <summary>Gets a single diagnostic service by id.</summary>
    /// <response code="200">The diagnostic service was found.</response>
    /// <response code="404">No diagnostic service was found for the given id.</response>
    [Authorize]
    // ADR-235: billing and the OP Report read these lists too, so "Open billing and bills" is enough to read them.
    [RequireAnyPermission("diagnostics.view", "finance-billing.view")]
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await _service.GetByIdAsync(id, cancellationToken);
        return result.IsSuccess ? Ok(Envelope(result.Value)) : MapFailure(result.ErrorCode!, result.Error!);
    }

    /// <summary>Updates a diagnostic service.</summary>
    /// <response code="200">The diagnostic service was updated.</response>
    /// <response code="400">The request failed validation, or the category/provider reference is invalid.</response>
    /// <response code="404">No diagnostic service was found for the given id.</response>
    [Authorize]
    [RequirePermission("diagnostics.edit")]
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateDiagnosticServiceRequest request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(BuildRequestRequiredError());
        }

        var validation = await _updateValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return BadRequest(BuildValidationError(validation));
        }

        var result = await _service.UpdateAsync(id, request, actorId: User.GetUserId(), cancellationToken);
        return result.IsSuccess ? Ok(Envelope(result.Value)) : MapFailure(result.ErrorCode!, result.Error!);
    }

    /// <summary>Soft-deletes a diagnostic service.</summary>
    /// <response code="204">The diagnostic service was deleted.</response>
    /// <response code="404">No diagnostic service was found for the given id.</response>
    [Authorize]
    [RequirePermission("diagnostics.delete")]
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var result = await _service.DeleteAsync(id, actorId: User.GetUserId(), cancellationToken);
        return result.IsSuccess ? NoContent() : MapFailure(result.ErrorCode!, result.Error!);
    }

    private static ApiResponse<DiagnosticServiceResponse> Envelope(DiagnosticServiceResponse? data) => new() { Data = data };

    private IActionResult MapFailure(string errorCode, string message)
    {
        var status = errorCode switch
        {
            MastersErrorCodes.NotFound => StatusCodes.Status404NotFound,
            MastersErrorCodes.DuplicateCode => StatusCodes.Status400BadRequest,
            MastersErrorCodes.InvalidCategory => StatusCodes.Status400BadRequest,
            MastersErrorCodes.InvalidProvider => StatusCodes.Status400BadRequest,
            _ => StatusCodes.Status400BadRequest,
        };

        var error = new ApiErrorResponse { ErrorCode = errorCode, Message = message, CorrelationId = HttpContext.GetCorrelationId(), Timestamp = DateTime.UtcNow };
        return StatusCode(status, error);
    }

    private ApiErrorResponse BuildValidationError(ValidationResult validation) => new()
    {
        ErrorCode = "VALIDATION.FAILED",
        Message = "One or more validation errors occurred.",
        ValidationErrors = validation.Errors.Select(e => new ValidationErrorItem { Field = e.PropertyName, Message = e.ErrorMessage }).ToList(),
        CorrelationId = HttpContext.GetCorrelationId(),
        Timestamp = DateTime.UtcNow,
    };

    private ApiErrorResponse BuildRequestRequiredError() => new()
    {
        ErrorCode = "VALIDATION.FAILED",
        Message = "The request body is missing or could not be parsed.",
        CorrelationId = HttpContext.GetCorrelationId(),
        Timestamp = DateTime.UtcNow,
    };
}

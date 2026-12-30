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
/// Consultant master CRUD — closes the gap Patients' PatientRegistration.Consultant left as
/// free text (per its own doc comment). Optionally links to Department (same-module).
/// </summary>
[ApiController]
[Route("api/v1/masters/consultants")]
public class ConsultantsController : ControllerBase
{
    private readonly IConsultantService _service;
    private readonly IValidator<CreateConsultantRequest> _createValidator;
    private readonly IValidator<UpdateConsultantRequest> _updateValidator;

    public ConsultantsController(
        IConsultantService service,
        IValidator<CreateConsultantRequest> createValidator,
        IValidator<UpdateConsultantRequest> updateValidator)
    {
        _service = service;
        _createValidator = createValidator;
        _updateValidator = updateValidator;
    }

    /// <summary>Creates a new consultant.</summary>
    /// <response code="201">The consultant was created.</response>
    /// <response code="400">The request failed validation, the code is already in use, or the referenced department doesn't exist.</response>
    [Authorize]
    [RequireAnyPermission("identity-administration.create", "identity-administration.ref-consultants")]
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateConsultantRequest request, CancellationToken cancellationToken)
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

    /// <summary>Lists consultants with paging, search, sorting, active-status, and department filtering.</summary>
    /// <response code="200">A page of consultants.</response>
    [Authorize]
    [HttpGet]
    public async Task<IActionResult> GetPaged([FromQuery] ConsultantListQuery query, CancellationToken cancellationToken)
    {
        var paged = await _service.GetPagedAsync(query, cancellationToken);
        var meta = new PaginationMeta { Page = paged.Page, PageSize = paged.PageSize, TotalCount = paged.TotalCount, TotalPages = paged.TotalPages };

        return Ok(new ApiResponse<IReadOnlyList<ConsultantResponse>> { Data = paged.Items, Meta = meta });
    }

    /// <summary>Gets a single consultant by id.</summary>
    /// <response code="200">The consultant was found.</response>
    /// <response code="404">No consultant was found for the given id.</response>
    [Authorize]
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await _service.GetByIdAsync(id, cancellationToken);
        return result.IsSuccess ? Ok(Envelope(result.Value)) : MapFailure(result.ErrorCode!, result.Error!);
    }

    /// <summary>Updates a consultant.</summary>
    /// <response code="200">The consultant was updated.</response>
    /// <response code="400">The request failed validation, or the referenced department doesn't exist.</response>
    /// <response code="404">No consultant was found for the given id.</response>
    [Authorize]
    [RequireAnyPermission("identity-administration.edit", "identity-administration.ref-consultants")]
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateConsultantRequest request, CancellationToken cancellationToken)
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

    /// <summary>Soft-deletes a consultant.</summary>
    /// <response code="204">The consultant was deleted.</response>
    /// <response code="404">No consultant was found for the given id.</response>
    [Authorize]
    [RequireAnyPermission("identity-administration.delete", "identity-administration.ref-consultants")]
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var result = await _service.DeleteAsync(id, actorId: User.GetUserId(), cancellationToken);
        return result.IsSuccess ? NoContent() : MapFailure(result.ErrorCode!, result.Error!);
    }

    /// <summary>Uploads (or replaces) a consultant's photo.</summary>
    /// <response code="200">The photo was uploaded.</response>
    /// <response code="400">The file failed validation (not JPG/PNG, over 2MB, or not a real image).</response>
    /// <response code="404">No consultant was found for the given id.</response>
    [Authorize]
    [RequireAnyPermission("identity-administration.edit", "identity-administration.ref-consultants")]
    [HttpPost("{id:guid}/photo")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> UploadPhoto(Guid id, IFormFile photo, CancellationToken cancellationToken)
    {
        if (photo is null || photo.Length == 0)
        {
            return BadRequest(new ApiErrorResponse
            {
                ErrorCode = MastersErrorCodes.InvalidFile,
                Message = "A photo file is required.",
                CorrelationId = HttpContext.GetCorrelationId(),
                Timestamp = DateTime.UtcNow,
            });
        }

        await using var stream = photo.OpenReadStream();
        var result = await _service.UploadPhotoAsync(
            id, stream, photo.FileName, photo.ContentType, photo.Length, actorId: User.GetUserId(), cancellationToken);
        return result.IsSuccess ? Ok(Envelope(result.Value)) : MapFailure(result.ErrorCode!, result.Error!);
    }

    private static ApiResponse<ConsultantResponse> Envelope(ConsultantResponse? data) => new() { Data = data };

    private IActionResult MapFailure(string errorCode, string message)
    {
        var status = errorCode switch
        {
            MastersErrorCodes.NotFound => StatusCodes.Status404NotFound,
            MastersErrorCodes.DuplicateCode => StatusCodes.Status400BadRequest,
            MastersErrorCodes.InvalidReference => StatusCodes.Status400BadRequest,
            MastersErrorCodes.InvalidFile => StatusCodes.Status400BadRequest,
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

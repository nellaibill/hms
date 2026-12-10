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
/// Consultation Type master CRUD — a patient registration's consultation category and its
/// standard fee (e.g. "Doctor's Consultation (In-house) - Regular", ₹200). Mirrors
/// AppointmentTypesController's shape.
/// </summary>
[ApiController]
[Route("api/v1/masters/consultation-types")]
public class ConsultationTypesController : ControllerBase
{
    private readonly IConsultationTypeService _service;
    private readonly IValidator<CreateConsultationTypeRequest> _createValidator;
    private readonly IValidator<UpdateConsultationTypeRequest> _updateValidator;

    public ConsultationTypesController(
        IConsultationTypeService service,
        IValidator<CreateConsultationTypeRequest> createValidator,
        IValidator<UpdateConsultationTypeRequest> updateValidator)
    {
        _service = service;
        _createValidator = createValidator;
        _updateValidator = updateValidator;
    }

    /// <summary>Creates a new consultation type.</summary>
    /// <response code="201">The consultation type was created.</response>
    /// <response code="400">The request failed validation, or the code is already in use.</response>
    [Authorize]
    [RequireAnyPermission("identity-administration.create", "identity-administration.ref-consultation-types")]
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateConsultationTypeRequest request, CancellationToken cancellationToken)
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

    /// <summary>Lists consultation types with paging, search, sorting, and active-status filtering.</summary>
    /// <response code="200">A page of consultation types.</response>
    [Authorize]
    [HttpGet]
    public async Task<IActionResult> GetPaged([FromQuery] ConsultationTypeListQuery query, CancellationToken cancellationToken)
    {
        var paged = await _service.GetPagedAsync(query, cancellationToken);
        var meta = new PaginationMeta { Page = paged.Page, PageSize = paged.PageSize, TotalCount = paged.TotalCount, TotalPages = paged.TotalPages };

        return Ok(new ApiResponse<IReadOnlyList<ConsultationTypeResponse>> { Data = paged.Items, Meta = meta });
    }

    /// <summary>Gets a single consultation type by id.</summary>
    /// <response code="200">The consultation type was found.</response>
    /// <response code="404">No consultation type was found for the given id.</response>
    [Authorize]
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await _service.GetByIdAsync(id, cancellationToken);
        return result.IsSuccess ? Ok(Envelope(result.Value)) : MapFailure(result.ErrorCode!, result.Error!);
    }

    /// <summary>Updates a consultation type.</summary>
    /// <response code="200">The consultation type was updated.</response>
    /// <response code="400">The request failed validation.</response>
    /// <response code="404">No consultation type was found for the given id.</response>
    [Authorize]
    [RequireAnyPermission("identity-administration.edit", "identity-administration.ref-consultation-types")]
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateConsultationTypeRequest request, CancellationToken cancellationToken)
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

    /// <summary>Soft-deletes a consultation type.</summary>
    /// <response code="204">The consultation type was deleted.</response>
    /// <response code="404">No consultation type was found for the given id.</response>
    [Authorize]
    [RequireAnyPermission("identity-administration.delete", "identity-administration.ref-consultation-types")]
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var result = await _service.DeleteAsync(id, actorId: User.GetUserId(), cancellationToken);
        return result.IsSuccess ? NoContent() : MapFailure(result.ErrorCode!, result.Error!);
    }

    private static ApiResponse<ConsultationTypeResponse> Envelope(ConsultationTypeResponse? data) => new() { Data = data };

    private IActionResult MapFailure(string errorCode, string message)
    {
        var status = errorCode switch
        {
            MastersErrorCodes.NotFound => StatusCodes.Status404NotFound,
            MastersErrorCodes.DuplicateCode => StatusCodes.Status400BadRequest,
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

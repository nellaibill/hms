using FluentValidation;
using HMS.Modules.Laboratory.Application;
using HMS.Modules.Laboratory.Contracts;
using HMS.Shared.Infrastructure;
using HMS.Shared.Kernel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace HMS.Modules.Laboratory.Endpoints;

/// <summary>
/// Laboratory Workflow → Reference Ranges (ADR-208): the lab's own normal ranges and units,
/// which the result forms fill in. Reading needs diagnostics.view, like the rest of the lab
/// workflow (the result forms read it too); saving needs diagnostics.edit or laboratory.edit
/// (ADR-215), the permissions that already guard verifying results. Results already saved keep
/// the range they were saved with.
/// </summary>
[ApiController]
[Authorize]
[RequireFeature("laboratory")]
[Route("api/v1/laboratory/reference-ranges")]
public class LabReferenceRangesController : ControllerBase
{
    private readonly ILabReferenceRangeService _service;
    private readonly IValidator<LabReferenceRangesRequest> _validator;

    public LabReferenceRangesController(ILabReferenceRangeService service, IValidator<LabReferenceRangesRequest> validator)
    {
        _service = service;
        _validator = validator;
    }

    /// <summary>The ranges the lab has saved; an empty list until it first saves them.</summary>
    [RequirePermission("diagnostics.view")]
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<LabReferenceRangesResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
        => Ok(new ApiResponse<LabReferenceRangesResponse> { Data = await _service.GetAsync(cancellationToken) });

    /// <summary>Replaces the saved ranges. They apply to results entered from now on.</summary>
    /// <response code="200">The ranges were saved.</response>
    /// <response code="400">A range is not a number, low is above high, or a line appears twice.</response>
    [RequireAnyPermission(LabPermissions.DiagnosticsEdit, LabPermissions.LabEdit)]
    [HttpPut]
    [ProducesResponseType(typeof(ApiResponse<LabReferenceRangesResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Update([FromBody] LabReferenceRangesRequest? request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(new ApiErrorResponse
            {
                ErrorCode = "VALIDATION.FAILED",
                Message = "The request body is missing or could not be parsed.",
                CorrelationId = HttpContext.GetCorrelationId(),
                Timestamp = DateTime.UtcNow,
            });
        }

        var validation = await _validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return BadRequest(new ApiErrorResponse
            {
                ErrorCode = "VALIDATION.FAILED",
                Message = "One or more validation errors occurred.",
                ValidationErrors = validation.Errors
                    .Select(e => new ValidationErrorItem { Field = e.PropertyName, Message = e.ErrorMessage })
                    .ToList(),
                CorrelationId = HttpContext.GetCorrelationId(),
                Timestamp = DateTime.UtcNow,
            });
        }

        var saved = await _service.UpdateAsync(request, User.GetUserId(), cancellationToken);
        return Ok(new ApiResponse<LabReferenceRangesResponse> { Data = saved });
    }
}

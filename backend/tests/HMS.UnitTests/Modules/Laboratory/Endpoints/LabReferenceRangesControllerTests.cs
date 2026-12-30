using System.Security.Claims;
using FluentAssertions;
using HMS.Modules.Laboratory.Application;
using HMS.Modules.Laboratory.Application.Validators;
using HMS.Modules.Laboratory.Contracts;
using HMS.Modules.Laboratory.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using Xunit;

namespace HMS.UnitTests.Modules.Laboratory.Endpoints;

/// <summary>ADR-208: the Reference Ranges page's save checks the ranges before storing them.</summary>
public class LabReferenceRangesControllerTests
{
    private readonly ILabReferenceRangeService _service = Substitute.For<ILabReferenceRangeService>();
    private readonly LabReferenceRangesController _sut;
    private readonly Guid _userId = Guid.NewGuid();

    public LabReferenceRangesControllerTests()
    {
        _sut = new LabReferenceRangesController(_service, new LabReferenceRangesRequestValidator())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("UserId", _userId.ToString())], "Test")),
                },
            },
        };
    }

    [Fact]
    public async Task Update_ReturnsBadRequest_AndSavesNothing_WhenLowIsAboveHigh()
    {
        var request = new LabReferenceRangesRequest
        {
            Entries = [new LabReferenceRangeEntry { Key = "line:sgot", All = new LabRangeBounds { Low = "40", High = "5" } }],
        };

        var result = await _sut.Update(request, CancellationToken.None);

        result.Should().BeOfType<BadRequestObjectResult>();
        await _service.DidNotReceive().UpdateAsync(Arg.Any<LabReferenceRangesRequest>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Update_SavesAsTheSignedInUser()
    {
        var request = new LabReferenceRangesRequest
        {
            Entries = [new LabReferenceRangeEntry { Key = "line:sgot", All = new LabRangeBounds { Low = "5", High = "40" } }],
        };
        _service.UpdateAsync(request, _userId, Arg.Any<CancellationToken>()).Returns(new LabReferenceRangesResponse { Entries = request.Entries });

        var result = await _sut.Update(request, CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>();
        await _service.Received(1).UpdateAsync(request, _userId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Update_ReturnsBadRequest_WhenNoBodyIsSent()
    {
        (await _sut.Update(null, CancellationToken.None)).Should().BeOfType<BadRequestObjectResult>();
    }
}

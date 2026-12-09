using System.Security.Claims;
using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using HMS.Modules.Billing.Application;
using HMS.Modules.Billing.Contracts;
using HMS.Modules.Billing.Endpoints;
using HMS.Shared.Infrastructure;
using HMS.Shared.Kernel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using Xunit;

namespace HMS.UnitTests.Modules.Billing.Endpoints;

// Controller-level, like InvoicesControllerTests: the Super Admin gate under test (ADR-106)
// reads the caller's LoginType claim, which lives in the Controller, not the Service.
public class InvoiceRevertRequestsControllerTests
{
    private readonly IInvoiceRevertService _service = Substitute.For<IInvoiceRevertService>();
    private readonly InvoiceRevertRequestsController _sut;

    public InvoiceRevertRequestsControllerTests()
    {
        var approveValidator = Substitute.For<IValidator<ApproveInvoiceRevertRequest>>();
        approveValidator.ValidateAsync(Arg.Any<ApproveInvoiceRevertRequest>(), Arg.Any<CancellationToken>()).Returns(new ValidationResult());
        var rejectValidator = Substitute.For<IValidator<RejectInvoiceRevertRequest>>();
        rejectValidator.ValidateAsync(Arg.Any<RejectInvoiceRevertRequest>(), Arg.Any<CancellationToken>()).Returns(new ValidationResult());

        _sut = new InvoiceRevertRequestsController(_service, Substitute.For<IValidator<CreateInvoiceRevertRequest>>(), approveValidator, rejectValidator);
        _service.ApproveAsync(Arg.Any<Guid>(), Arg.Any<ApproveInvoiceRevertRequest>(), Arg.Any<Guid?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Result<InvoiceRevertRequestResponse>.Success(new InvoiceRevertRequestResponse()));
        _service.RejectAsync(Arg.Any<Guid>(), Arg.Any<RejectInvoiceRevertRequest>(), Arg.Any<Guid?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Result<InvoiceRevertRequestResponse>.Success(new InvoiceRevertRequestResponse()));
    }

    [Theory]
    [InlineData("admin")]
    [InlineData("receptionist")]
    [InlineData("accounts")]
    public async Task Approve_IsForbiddenForAnyoneButASuperAdmin(string loginType)
    {
        SetCaller(loginType);

        var result = await _sut.Approve(Guid.NewGuid(), new ApproveInvoiceRevertRequest(), CancellationToken.None);

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        await _service.DidNotReceive().ApproveAsync(Arg.Any<Guid>(), Arg.Any<ApproveInvoiceRevertRequest>(), Arg.Any<Guid?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reject_IsForbiddenForAnyoneButASuperAdmin()
    {
        SetCaller("admin");

        var result = await _sut.Reject(Guid.NewGuid(), new RejectInvoiceRevertRequest { Notes = "No" }, CancellationToken.None);

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        await _service.DidNotReceive().RejectAsync(Arg.Any<Guid>(), Arg.Any<RejectInvoiceRevertRequest>(), Arg.Any<Guid?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Approve_PassesASuperAdminsIdAndUsernameToTheService()
    {
        var userId = SetCaller("superAdmin", "superadmin");
        var id = Guid.NewGuid();

        var result = await _sut.Approve(id, null, CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>();
        await _service.Received(1).ApproveAsync(id, Arg.Any<ApproveInvoiceRevertRequest>(), userId, "superadmin", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reject_AllowsASuperAdmin()
    {
        SetCaller("superAdmin");

        var result = await _sut.Reject(Guid.NewGuid(), new RejectInvoiceRevertRequest { Notes = "Consultation was given" }, CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>();
    }

    // ADR-228: an Admin (the "admin" login type, or a role named "Admin", which signs in as
    // "staff") or a Super Admin cancels a bill from any day, without approval.
    [Theory]
    [InlineData("superAdmin", "Super Admin", true)]
    [InlineData("admin", "Hospital Administrator", true)]
    [InlineData("staff", "Admin", true)]
    [InlineData("receptionist", "Receptionist", false)]
    [InlineData("staff", "OP Staff", false)]
    public async Task Create_TellsTheServiceWhetherTheCallerIsAnAdminOrSuperAdmin(string loginType, string roleName, bool expected)
    {
        var userId = SetCaller(loginType, "user1", roleName);
        var validator = Substitute.For<IValidator<CreateInvoiceRevertRequest>>();
        validator.ValidateAsync(Arg.Any<CreateInvoiceRevertRequest>(), Arg.Any<CancellationToken>()).Returns(new ValidationResult());
        var sut = new InvoiceRevertRequestsController(_service, validator, Substitute.For<IValidator<ApproveInvoiceRevertRequest>>(), Substitute.For<IValidator<RejectInvoiceRevertRequest>>())
        {
            ControllerContext = _sut.ControllerContext,
        };
        _service.CreateAsync(Arg.Any<Guid>(), Arg.Any<CreateInvoiceRevertRequest>(), Arg.Any<Guid?>(), Arg.Any<string?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result<InvoiceRevertRequestResponse>.Success(new InvoiceRevertRequestResponse()));
        var invoiceId = Guid.NewGuid();

        await sut.Create(invoiceId, new CreateInvoiceRevertRequest { Reason = "Wrong consultant billed" }, CancellationToken.None);
        _service.GetForInvoiceAsync(Arg.Any<Guid>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result<InvoiceRevertStatusResponse>.Success(new InvoiceRevertStatusResponse()));
        await sut.GetForInvoice(invoiceId, CancellationToken.None);

        await _service.Received(1).CreateAsync(invoiceId, Arg.Any<CreateInvoiceRevertRequest>(), userId, "user1", expected, Arg.Any<CancellationToken>());
        await _service.Received(1).GetForInvoiceAsync(invoiceId, expected, Arg.Any<CancellationToken>());
    }

    // Approving someone else's request stays Super Admin only, even for a role named "Admin".
    [Fact]
    public async Task Approve_IsStillForbiddenForARoleNamedAdmin()
    {
        SetCaller("staff", roleName: "Admin");

        var result = await _sut.Approve(Guid.NewGuid(), new ApproveInvoiceRevertRequest(), CancellationToken.None);

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
    }

    private Guid SetCaller(string loginType, string username = "user1", string? roleName = null)
    {
        var userId = Guid.NewGuid();
        var claims = new List<Claim> { new("UserId", userId.ToString()), new("Username", username), new("LoginType", loginType) };
        if (roleName is not null)
        {
            claims.Add(new Claim("RoleName", roleName));
        }

        _sut.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")) },
        };
        return userId;
    }

    // The front desk raises revert requests, and the Receptionist role has finance-billing.create
    // but not .edit — so raising one must only need create.
    [Fact]
    public void Create_RequiresOnlyTheBillCreatePermission()
    {
        var attribute = typeof(InvoiceRevertRequestsController).GetMethod(nameof(InvoiceRevertRequestsController.Create))!
            .GetCustomAttributes(typeof(RequirePermissionAttribute), inherit: false)
            .Cast<RequirePermissionAttribute>()
            .Single();

        attribute.GetRequirements().Cast<PermissionRequirement>().Single().PermissionKey.Should().Be("finance-billing.create");
    }

    // Whoever can raise a revert gets the suggestions for its reason.
    [Fact]
    public void GetReasonSuggestions_RequiresTheBillCreatePermission()
    {
        var attribute = typeof(InvoiceRevertRequestsController).GetMethod(nameof(InvoiceRevertRequestsController.GetReasonSuggestions))!
            .GetCustomAttributes(typeof(RequirePermissionAttribute), inherit: false)
            .Cast<RequirePermissionAttribute>()
            .Single();

        attribute.GetRequirements().Cast<PermissionRequirement>().Single().PermissionKey.Should().Be("finance-billing.create");
    }
}

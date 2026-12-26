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

    // ADR-232: "Approve cancellation requests" is a Roles page switch; a Super Admin always has it.
    [Fact]
    public async Task Approve_AllowsARoleWithApproveCancellations()
    {
        var userId = SetCaller("staff", "manager1", "Accounts Manager", permissions: ["finance-billing.cancel-approve"]);
        var id = Guid.NewGuid();

        var result = await _sut.Approve(id, null, CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>();
        await _service.Received(1).ApproveAsync(id, Arg.Any<ApproveInvoiceRevertRequest>(), userId, "manager1", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_IsForbiddenForARoleWithoutCancelBill()
    {
        SetCaller("receptionist", permissions: ["finance-billing.bill-consultation"]);
        var validator = Substitute.For<IValidator<CreateInvoiceRevertRequest>>();
        validator.ValidateAsync(Arg.Any<CreateInvoiceRevertRequest>(), Arg.Any<CancellationToken>()).Returns(new ValidationResult());
        var sut = new InvoiceRevertRequestsController(_service, validator, Substitute.For<IValidator<ApproveInvoiceRevertRequest>>(), Substitute.For<IValidator<RejectInvoiceRevertRequest>>())
        {
            ControllerContext = _sut.ControllerContext,
        };

        var result = await sut.Create(Guid.NewGuid(), new CreateInvoiceRevertRequest { Reason = "Wrong consultant billed" }, CancellationToken.None);

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        await _service.DidNotReceive().CreateAsync(Arg.Any<Guid>(), Arg.Any<CreateInvoiceRevertRequest>(), Arg.Any<Guid?>(), Arg.Any<string?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetForInvoice_HidesCancelBillFromARoleWithoutIt()
    {
        SetCaller("receptionist", permissions: ["finance-billing.bill-consultation"]);
        _service.GetForInvoiceAsync(Arg.Any<Guid>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result<InvoiceRevertStatusResponse>.Success(new InvoiceRevertStatusResponse { CanRequest = true }));

        var result = await _sut.GetForInvoice(Guid.NewGuid(), CancellationToken.None);

        var status = result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeOfType<ApiResponse<InvoiceRevertStatusResponse>>().Which.Data!;
        status.CanRequest.Should().BeFalse();
        status.IneligibleReason.Should().Contain("Cancel Bill");
    }

    [Theory]
    [InlineData(new[] { "finance-billing.bill-cancel" }, false)]
    [InlineData(new[] { "finance-billing.bill-cancel-any-day" }, true)]
    public async Task GetForInvoice_TellsTheServiceWhetherTheRoleCancelsAnyDaysBill(string[] permissions, bool expected)
    {
        SetCaller("staff", roleName: "Admin", permissions: permissions);
        _service.GetForInvoiceAsync(Arg.Any<Guid>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result<InvoiceRevertStatusResponse>.Success(new InvoiceRevertStatusResponse { CanRequest = true }));
        var invoiceId = Guid.NewGuid();

        await _sut.GetForInvoice(invoiceId, CancellationToken.None);

        await _service.Received(1).GetForInvoiceAsync(invoiceId, expected, Arg.Any<CancellationToken>());
    }

    /// <summary>A caller who can bill (finance-billing.create). Without <paramref name="permissions"/>
    /// the token is one from before ADR-232; with them it is a current one holding exactly those
    /// Billing keys.</summary>
    private static readonly DateTimeOffset TodayStart = new(HospitalTimeZone.TodayStartUtc, TimeSpan.Zero);

    // ADR-281: days before yesterday are for an Admin and a Super Admin only.
    [Theory]
    [InlineData("receptionist", "Receptionist", -1)]
    [InlineData("staff", "Admin", -25)]
    [InlineData("superAdmin", "Super Admin", -25)]
    public async Task GetCancelledBills_OverAMonth_StartsYesterdayUnlessTheCallerIsAnAdminOrSuperAdmin(string loginType, string roleName, int expectedDay)
    {
        SetCaller(loginType, roleName: roleName);
        _service.GetCancelledBillsAsync(Arg.Any<CancelledBillListQuery>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<CancelledBillResponse>>.Success([]));

        await _sut.GetCancelledBills(new CancelledBillListQuery { From = TodayStart.AddDays(-25), To = TodayStart.AddDays(1) }, CancellationToken.None);

        await _service.Received(1).GetCancelledBillsAsync(
            Arg.Is<CancelledBillListQuery>(q => q.From == TodayStart.AddDays(expectedDay) && q.To == TodayStart.AddDays(1)), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetCancelledBills_ForAReceptionistAskingForTheDayBeforeYesterday_IsEmpty()
    {
        SetCaller("receptionist", roleName: "Receptionist");

        var result = await _sut.GetCancelledBills(new CancelledBillListQuery { From = TodayStart.AddDays(-2), To = TodayStart.AddDays(-1) }, CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>();
        await _service.DidNotReceiveWithAnyArgs().GetCancelledBillsAsync(default!, default, default);
    }

    [Theory]
    [InlineData("receptionist", "Receptionist", true)]
    [InlineData("staff", "Admin", false)]
    public async Task GetPaged_LimitsPastRequestsToSinceYesterdayUnlessTheCallerIsAnAdminOrSuperAdmin(string loginType, string roleName, bool sinceYesterday)
    {
        SetCaller(loginType, roleName: roleName);
        _service.GetPagedAsync(Arg.Any<InvoiceRevertRequestListQuery>(), Arg.Any<CancellationToken>()).Returns(new PagedResult<InvoiceRevertRequestResponse>([], 1, 20, 0));
        DateTimeOffset? expected = sinceYesterday ? TodayStart.AddDays(-1) : null;

        // What the caller sends for it is never used.
        await _sut.GetPaged(new InvoiceRevertRequestListQuery { HistoryFrom = TodayStart.AddYears(-1) }, CancellationToken.None);

        await _service.Received(1).GetPagedAsync(Arg.Is<InvoiceRevertRequestListQuery>(q => q.HistoryFrom == expected), Arg.Any<CancellationToken>());
    }

    private Guid SetCaller(string loginType, string username = "user1", string? roleName = null, string[]? permissions = null)
    {
        var userId = Guid.NewGuid();
        var claims = new List<Claim> { new("UserId", userId.ToString()), new("Username", username), new("LoginType", loginType), new("Permission", "finance-billing.create") };
        if (roleName is not null)
        {
            claims.Add(new Claim("RoleName", roleName));
        }

        if (permissions is not null)
        {
            claims.Add(new Claim(PermissionClaims.VersionClaimType, PermissionClaims.CurrentVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            claims.AddRange(permissions.Select(key => new Claim("Permission", key)));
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

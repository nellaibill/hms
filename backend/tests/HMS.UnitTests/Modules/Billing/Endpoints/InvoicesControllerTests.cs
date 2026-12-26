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

// Controller-level, same rationale as ProductsControllerTests (ADR-077): who may approve their
// own discount (ADR-109) comes from the caller's ClaimsPrincipal, which lives in the
// Controller, not the Service.
public class InvoicesControllerTests
{
    private readonly IInvoiceService _service = Substitute.For<IInvoiceService>();
    private readonly IValidator<CreateInvoiceRequest> _createValidator = Substitute.For<IValidator<CreateInvoiceRequest>>();
    private readonly InvoicesController _sut;

    public InvoicesControllerTests()
    {
        _createValidator.ValidateAsync(Arg.Any<CreateInvoiceRequest>(), Arg.Any<CancellationToken>())
            .Returns(new ValidationResult());
        var payValidator = Substitute.For<IValidator<PayInvoiceRequest>>();
        payValidator.ValidateAsync(Arg.Any<PayInvoiceRequest>(), Arg.Any<CancellationToken>()).Returns(new ValidationResult());
        _sut = new InvoicesController(_service, _createValidator, Substitute.For<IValidator<UpdateInvoiceRequest>>(), Substitute.For<IValidator<VoidInvoiceRequest>>(), payValidator);
        _service.CreateAsync(Arg.Any<CreateInvoiceRequest>(), Arg.Any<BillingActor>(), Arg.Any<CancellationToken>())
            .Returns(Result<InvoiceResponse>.Success(new InvoiceResponse { Id = Guid.NewGuid() }));
    }

    [Fact]
    public async Task Create_PassesASuperAdminCallerAsOneWhoseDiscountNeedsNoApproval()
    {
        var userId = SetCaller("superAdmin", "superadmin");
        var request = BuildRequest(discount: 100);

        var result = await _sut.Create(request, CancellationToken.None);

        result.Should().BeOfType<CreatedAtActionResult>();
        await _service.Received(1).CreateAsync(request, new BillingActor(userId, "superadmin", IsSuperAdmin: true), Arg.Any<CancellationToken>());
    }

    // ADR-236: a role with "Approve discounts" decides discounts the way the Super Admin does, so
    // its own discount applies at once (was ADR-109's Super Admin only).
    [Theory]
    [InlineData("admin")]
    [InlineData("receptionist")]
    [InlineData("accounts")]
    public async Task Create_PassesACallerWithApproveDiscountsAsOneWhoseDiscountAppliesAtOnce(string loginType)
    {
        var userId = SetCaller(loginType, "reception1", includingDiscountApprove: true);
        var request = BuildRequest(discount: 100);

        var result = await _sut.Create(request, CancellationToken.None);

        result.Should().BeOfType<CreatedAtActionResult>();
        // An Admin is also flagged as editing any day's bill (ADR-228).
        await _service.Received(1).CreateAsync(request, new BillingActor(userId, "reception1", IsSuperAdmin: false, EditsAnyDay: loginType == "admin", ApprovesDiscounts: true), Arg.Any<CancellationToken>());
    }

    // Without the switch the discount becomes a request (ADR-109) — also for a session signed in
    // before the billing permissions were split, which can create bills.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Create_PassesACallerWithoutApproveDiscountsAsOneWhoseDiscountNeedsApproval(bool currentToken)
    {
        var userId = SetCaller("receptionist", "reception1", permissions: currentToken ? ["finance-billing.create", "finance-billing.bill-consultation"] : null);
        var request = BuildRequest(discount: 100);

        var result = await _sut.Create(request, CancellationToken.None);

        result.Should().BeOfType<CreatedAtActionResult>();
        await _service.Received(1).CreateAsync(request, new BillingActor(userId, "reception1", IsSuperAdmin: false), Arg.Any<CancellationToken>());
    }

    // ADR-228: an Admin — the "admin" login type, or a role named "Admin" (which signs in as
    // "staff") — and a Super Admin get Edit Bill on any day's bill; everyone else today's only.
    [Theory]
    [InlineData("superAdmin", "Super Admin", true)]
    [InlineData("admin", "Hospital Administrator", true)]
    [InlineData("staff", "Admin", true)]
    [InlineData("staff", " admin ", true)]
    [InlineData("receptionist", "Receptionist", false)]
    [InlineData("staff", "OP Staff", false)]
    [InlineData("doctor", "Doctor / Consultant", false)]
    public async Task GetEditStatus_TellsTheServiceWhetherTheCallerIsAnAdminOrSuperAdmin(string loginType, string roleName, bool expected)
    {
        SetCaller(loginType, roleName: roleName);
        _service.GetEditStatusAsync(Arg.Any<Guid>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result<InvoiceEditStatusResponse>.Success(new InvoiceEditStatusResponse()));
        var invoiceId = Guid.NewGuid();

        await _sut.GetEditStatus(invoiceId, CancellationToken.None);

        await _service.Received(1).GetEditStatusAsync(invoiceId, expected, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("superAdmin", "Super Admin", true, false)]
    [InlineData("staff", "Admin", false, true)]
    [InlineData("admin", "Hospital Administrator", false, true)]
    [InlineData("receptionist", "Receptionist", false, false)]
    public async Task Update_PassesAnAdminAsOneWhoEditsAnyDaysBill(string loginType, string roleName, bool isSuperAdmin, bool isAdmin)
    {
        var userId = SetCaller(loginType, "user1", roleName: roleName);
        _service.UpdateAsync(Arg.Any<Guid>(), Arg.Any<UpdateInvoiceRequest>(), Arg.Any<BillingActor>(), Arg.Any<CancellationToken>())
            .Returns(Result<InvoiceResponse>.Success(new InvoiceResponse { Id = Guid.NewGuid() }));
        var validator = Substitute.For<IValidator<UpdateInvoiceRequest>>();
        validator.ValidateAsync(Arg.Any<UpdateInvoiceRequest>(), Arg.Any<CancellationToken>()).Returns(new ValidationResult());
        var payValidator = Substitute.For<IValidator<PayInvoiceRequest>>();
        var sut = new InvoicesController(_service, _createValidator, validator, Substitute.For<IValidator<VoidInvoiceRequest>>(), payValidator) { ControllerContext = _sut.ControllerContext };
        var request = new UpdateInvoiceRequest();

        await sut.Update(Guid.NewGuid(), request, CancellationToken.None);

        var expected = new BillingActor(userId, "user1", isSuperAdmin, EditsAnyDay: isAdmin);
        expected.CanEditAnyDay.Should().Be(isSuperAdmin || isAdmin);
        await _service.Received(1).UpdateAsync(Arg.Any<Guid>(), request, expected, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Pay_ReturnsConflictWhileADiscountIsWaitingForApproval()
    {
        SetCaller("receptionist");
        _service.PayAsync(Arg.Any<Guid>(), Arg.Any<PayInvoiceRequest>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result<InvoiceResponse>.Failure(BillingErrorCodes.DiscountApprovalPending, "Waiting"));

        var result = await _sut.Pay(Guid.NewGuid(), new PayInvoiceRequest(), CancellationToken.None);

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status409Conflict);
    }

    // The front desk collects payment once a discount is decided, and the Receptionist role has
    // finance-billing.create but not .edit — so collecting must only need create.
    [Fact]
    public void Pay_RequiresOnlyTheBillCreatePermission()
    {
        var attribute = typeof(InvoicesController).GetMethod(nameof(InvoicesController.Pay))!
            .GetCustomAttributes(typeof(RequirePermissionAttribute), inherit: false)
            .Cast<RequirePermissionAttribute>()
            .Single();

        attribute.GetRequirements().Cast<PermissionRequirement>().Single().PermissionKey.Should().Be("finance-billing.create");
    }

    // The scoping under test here needs a ConsultantId/RoleName claim, which no existing
    // Create test cares about — a separate helper from SetCaller(bool) rather than adding
    // unused parameters to it.
    [Fact]
    public async Task GetProcedures_OverridesConsultantIdFilter_WhenCallerIsAScopedConsultant()
    {
        var ownConsultantId = Guid.NewGuid();
        var otherConsultantId = Guid.NewGuid();
        SetCallerConsultant(ownConsultantId, "Doctor / Consultant");
        _service.GetProcedureLineItemsAsync(Arg.Any<ProcedureListQuery>(), Arg.Any<CancellationToken>())
            .Returns(new PagedResult<ProcedureListItem>([], 1, 20, 0));

        await _sut.GetProcedures(new ProcedureListQuery { ConsultantId = otherConsultantId.ToString() }, CancellationToken.None);

        await _service.Received(1).GetProcedureLineItemsAsync(
            Arg.Is<ProcedureListQuery>(q => q.ConsultantId == ownConsultantId.ToString()),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetProcedures_LeavesConsultantIdFilterAlone_WhenCallerIsNotAScopedConsultant()
    {
        SetCallerConsultant(Guid.NewGuid(), "Hospital Administrator");
        _service.GetProcedureLineItemsAsync(Arg.Any<ProcedureListQuery>(), Arg.Any<CancellationToken>())
            .Returns(new PagedResult<ProcedureListItem>([], 1, 20, 0));

        var requestedConsultantId = Guid.NewGuid().ToString();
        await _sut.GetProcedures(new ProcedureListQuery { ConsultantId = requestedConsultantId }, CancellationToken.None);

        await _service.Received(1).GetProcedureLineItemsAsync(
            Arg.Is<ProcedureListQuery>(q => q.ConsultantId == requestedConsultantId),
            Arg.Any<CancellationToken>());
    }

    // ADR-232: Roles → Billing says which services a role may bill.
    [Fact]
    public async Task Create_RefusesAServiceTheRoleMayNotBill()
    {
        SetCaller("receptionist", permissions: ["finance-billing.bill-radiology"]);

        var result = await _sut.Create(BuildRequest(discount: 0), CancellationToken.None);

        var refused = result.Should().BeOfType<ObjectResult>().Subject;
        refused.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        refused.Value.Should().BeOfType<ApiErrorResponse>().Which.ErrorCode.Should().Be(BillingErrorCodes.NotPermitted);
        await _service.DidNotReceive().CreateAsync(Arg.Any<CreateInvoiceRequest>(), Arg.Any<BillingActor>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_BillsAServiceTheRoleMayBill()
    {
        SetCaller("receptionist", permissions: ["finance-billing.bill-consultation"]);

        var result = await _sut.Create(BuildRequest(discount: 0), CancellationToken.None);

        result.Should().BeOfType<CreatedAtActionResult>();
    }

    // A session signed in before ADR-232 has only finance-billing.create: it bills every service, as before.
    [Fact]
    public async Task Create_LetsASessionFromBeforeTheSplitBillEveryService()
    {
        SetCaller("receptionist");

        var result = await _sut.Create(BuildRequest(discount: 0), CancellationToken.None);

        result.Should().BeOfType<CreatedAtActionResult>();
    }

    [Fact]
    public async Task Create_LetsASuperAdminBillEveryServiceWithoutTheKeys()
    {
        SetCaller("superAdmin", permissions: []);

        var result = await _sut.Create(BuildRequest(discount: 0), CancellationToken.None);

        result.Should().BeOfType<CreatedAtActionResult>();
    }

    [Fact]
    public async Task GetEditStatus_HidesEditBillFromARoleWithoutIt()
    {
        SetCaller("receptionist", permissions: ["finance-billing.bill-consultation"]);
        _service.GetEditStatusAsync(Arg.Any<Guid>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result<InvoiceEditStatusResponse>.Success(new InvoiceEditStatusResponse { CanEdit = true }));

        var result = await _sut.GetEditStatus(Guid.NewGuid(), CancellationToken.None);

        var status = result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeOfType<ApiResponse<InvoiceEditStatusResponse>>().Which.Data!;
        status.CanEdit.Should().BeFalse();
        status.Reason.Should().Contain("Edit Bill");
    }

    // Since ADR-232 the switch decides any day's edit, not the role's name.
    [Theory]
    [InlineData("staff", "Admin", new[] { "finance-billing.bill-edit" }, false)]
    [InlineData("receptionist", "Receptionist", new[] { "finance-billing.bill-edit-any-day" }, true)]
    [InlineData("receptionist", "Receptionist", new[] { "finance-billing.bill-edit" }, false)]
    public async Task GetEditStatus_TellsTheServiceWhetherTheRoleEditsAnyDaysBill(string loginType, string roleName, string[] permissions, bool expected)
    {
        SetCaller(loginType, roleName: roleName, permissions: permissions);
        _service.GetEditStatusAsync(Arg.Any<Guid>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result<InvoiceEditStatusResponse>.Success(new InvoiceEditStatusResponse { CanEdit = true }));
        var invoiceId = Guid.NewGuid();

        var result = await _sut.GetEditStatus(invoiceId, CancellationToken.None);

        await _service.Received(1).GetEditStatusAsync(invoiceId, expected, Arg.Any<CancellationToken>());
        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeOfType<ApiResponse<InvoiceEditStatusResponse>>().Which.Data!.CanEdit.Should().BeTrue();
    }

    [Fact]
    public async Task Update_IsForbiddenForARoleWithoutEditBill()
    {
        SetCaller("receptionist", permissions: ["finance-billing.bill-consultation"]);
        var validator = Substitute.For<IValidator<UpdateInvoiceRequest>>();
        validator.ValidateAsync(Arg.Any<UpdateInvoiceRequest>(), Arg.Any<CancellationToken>()).Returns(new ValidationResult());
        var sut = new InvoicesController(_service, _createValidator, validator, Substitute.For<IValidator<VoidInvoiceRequest>>(), Substitute.For<IValidator<PayInvoiceRequest>>()) { ControllerContext = _sut.ControllerContext };

        var result = await sut.Update(Guid.NewGuid(), new UpdateInvoiceRequest(), CancellationToken.None);

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        await _service.DidNotReceive().UpdateAsync(Arg.Any<Guid>(), Arg.Any<UpdateInvoiceRequest>(), Arg.Any<BillingActor>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Update_RefusesALineAddedForAServiceTheRoleMayNotBill()
    {
        SetCaller("receptionist", permissions: ["finance-billing.bill-edit", "finance-billing.bill-consultation"]);
        var validator = Substitute.For<IValidator<UpdateInvoiceRequest>>();
        validator.ValidateAsync(Arg.Any<UpdateInvoiceRequest>(), Arg.Any<CancellationToken>()).Returns(new ValidationResult());
        var sut = new InvoicesController(_service, _createValidator, validator, Substitute.For<IValidator<VoidInvoiceRequest>>(), Substitute.For<IValidator<PayInvoiceRequest>>()) { ControllerContext = _sut.ControllerContext };
        var request = new UpdateInvoiceRequest
        {
            Items =
            [
                new UpdateInvoiceLineItemRequest { Id = Guid.NewGuid(), BillingType = BillingType.Laboratory, Quantity = 1, UnitPrice = 100 },
                new UpdateInvoiceLineItemRequest { BillingType = BillingType.Laboratory, Quantity = 1, UnitPrice = 100 },
            ],
        };

        var result = await sut.Update(Guid.NewGuid(), request, CancellationToken.None);

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
    }

    /// <summary>A caller who can bill (finance-billing.create, which every billing action here
    /// needs). Without <paramref name="permissions"/> the token is one from before ADR-232 (no
    /// PermissionsVersion claim); with them it is a current one holding exactly those Billing keys.</summary>
    /// <summary>ADR-270: the Lab OP Report's Report Generation Time column.</summary>
    [Fact]
    public async Task GetLabReportTimes_PassesTheListedBills_OnceEach()
    {
        SetCaller("hospital");
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var savedAt = new DateTime(2026, 12, 23, 6, 42, 0, DateTimeKind.Utc);
        _service.GetLabReportTimesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns([new InvoiceLabReportTimeResponse { InvoiceId = first, ReportGeneratedAt = savedAt }]);

        var result = await _sut.GetLabReportTimes($"{first}, {second},{first}", CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeOfType<ApiResponse<IReadOnlyList<InvoiceLabReportTimeResponse>>>()
            .Which.Data.Should().ContainSingle().Which.InvoiceId.Should().Be(first);
        await _service.Received(1).GetLabReportTimesAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 2 && ids.Contains(first) && ids.Contains(second)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetLabReportTimes_RefusesSomethingThatIsNotABillId_AndTooManyBills()
    {
        SetCaller("hospital");

        var notAnId = await _sut.GetLabReportTimes($"{Guid.NewGuid()},9024", CancellationToken.None);
        var tooMany = await _sut.GetLabReportTimes(string.Join(',', Enumerable.Range(0, 201).Select(_ => Guid.NewGuid())), CancellationToken.None);

        notAnId.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
        tooMany.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
        await _service.DidNotReceive().GetLabReportTimesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetLabReportTimes_WithNoBills_ReturnsNone()
    {
        SetCaller("hospital");
        _service.GetLabReportTimesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns([]);

        var result = await _sut.GetLabReportTimes(null, CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeOfType<ApiResponse<IReadOnlyList<InvoiceLabReportTimeResponse>>>()
            .Which.Data.Should().BeEmpty();
    }

    private static readonly DateTimeOffset TodayStart = new(HospitalTimeZone.TodayStartUtc, TimeSpan.Zero);

    // ADR-281: only an Admin and a Super Admin see bills from before yesterday; everyone else's
    // lists start yesterday at the earliest, whatever dates are asked for.
    [Theory]
    [InlineData("receptionist", "Receptionist", -30, -1)]
    [InlineData("receptionist", "Receptionist", null, -1)]
    [InlineData("receptionist", "Receptionist", 0, 0)]
    [InlineData("labTechnician", "Lab Technician", -2, -1)]
    [InlineData("staff", "Scan Technician", -2, -1)]
    [InlineData("doctor", "Doctor / Consultant", -1, -1)]
    [InlineData("staff", "Admin", -30, -30)]
    [InlineData("superAdmin", "Super Admin", null, null)]
    public async Task GetPaged_StartsTheListYesterdayAtTheEarliestUnlessTheCallerIsAnAdminOrSuperAdmin(string loginType, string roleName, int? askedDay, int? expectedDay)
    {
        SetCaller(loginType, roleName: roleName);
        _service.GetPagedAsync(Arg.Any<InvoiceListQuery>(), Arg.Any<CancellationToken>()).Returns(new PagedResult<InvoiceResponse>([], 1, 20, 0));
        var to = TodayStart.AddDays(1);

        await _sut.GetPaged(new InvoiceListQuery { CreatedFrom = askedDay is { } day ? TodayStart.AddDays(day) : null, CreatedTo = to }, CancellationToken.None);

        DateTimeOffset? expected = expectedDay is { } expectedOffset ? TodayStart.AddDays(expectedOffset) : null;
        await _service.Received(1).GetPagedAsync(Arg.Is<InvoiceListQuery>(q => q.CreatedFrom == expected && q.CreatedTo == to), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("receptionist", "Receptionist", true)]
    [InlineData("staff", "Admin", false)]
    public async Task GetRecent_ListsBillsSinceYesterdayUnlessTheCallerIsAnAdminOrSuperAdmin(string loginType, string roleName, bool sinceYesterday)
    {
        SetCaller(loginType, roleName: roleName);
        _service.GetRecentAsync(Arg.Any<int>(), Arg.Any<AccountCategory?>(), Arg.Any<string?>(), Arg.Any<DateTimeOffset?>(), Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<RecentPatientBillResponse>>.Success([]));

        await _sut.GetRecent(10, AccountCategory.Op, CancellationToken.None);

        await _service.Received(1).GetRecentAsync(10, AccountCategory.Op, Arg.Any<string?>(), sinceYesterday ? TodayStart.AddDays(-1) : null, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("receptionist", "Receptionist", -1)]
    [InlineData("staff", "Admin", -25)]
    [InlineData("superAdmin", "Super Admin", -25)]
    public async Task GetCollections_OverAMonth_StartsYesterdayUnlessTheCallerIsAnAdminOrSuperAdmin(string loginType, string roleName, int expectedDay)
    {
        SetCaller(loginType, roleName: roleName);
        GivenCollections();

        await _sut.GetCollections(new CollectionListQuery { From = TodayStart.AddDays(-25), To = TodayStart.AddDays(1) }, CancellationToken.None);

        await _service.Received(1).GetCollectionsAsync(
            Arg.Is<CollectionListQuery>(q => q.From == TodayStart.AddDays(expectedDay) && q.To == TodayStart.AddDays(1)), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    // Early in the morning the front desk still needs yesterday's figures.
    [Fact]
    public async Task GetCollections_ForAReceptionistAskingForYesterdayOnly_IsYesterday()
    {
        SetCaller("receptionist", roleName: "Receptionist");
        GivenCollections();
        var query = new CollectionListQuery { From = TodayStart.AddDays(-1), To = TodayStart };

        await _sut.GetCollections(query, CancellationToken.None);

        await _service.Received(1).GetCollectionsAsync(query, Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetCollections_ForAReceptionistAskingForTheDayBeforeYesterday_IsEmpty()
    {
        SetCaller("receptionist", roleName: "Receptionist");

        var result = await _sut.GetCollections(new CollectionListQuery { From = TodayStart.AddDays(-2), To = TodayStart.AddDays(-1) }, CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeOfType<ApiResponse<IReadOnlyList<CollectionPaymentResponse>>>().Which.Data.Should().BeEmpty();
        await _service.DidNotReceiveWithAnyArgs().GetCollectionsAsync(default!, default, default);
    }

    // The printout of an older bill still says how it was paid.
    [Fact]
    public async Task GetCollections_ForOneBill_KeepsItsOwnDates()
    {
        SetCaller("receptionist", roleName: "Receptionist");
        GivenCollections();
        var query = new CollectionListQuery { From = TodayStart.AddDays(-12), To = TodayStart.AddDays(1), InvoiceId = Guid.NewGuid() };

        await _sut.GetCollections(query, CancellationToken.None);

        await _service.Received(1).GetCollectionsAsync(query, Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    // A missing date is still refused by the service, not quietly turned into today.
    [Fact]
    public async Task GetCollections_WithNoDates_ReachesTheServiceAsAsked()
    {
        SetCaller("receptionist", roleName: "Receptionist");
        GivenCollections();

        await _sut.GetCollections(new CollectionListQuery(), CancellationToken.None);

        await _service.Received(1).GetCollectionsAsync(new CollectionListQuery(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    private void GivenCollections()
        => _service.GetCollectionsAsync(Arg.Any<CollectionListQuery>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<CollectionPaymentResponse>>.Success([]));

    private Guid SetCaller(string loginType, string username = "user1", bool includingDiscountApprove = false, string? roleName = null, string[]? permissions = null)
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

        if (includingDiscountApprove)
        {
            claims.Add(new Claim("Permission", "finance-billing.discount-approve"));
        }

        _sut.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")) },
        };
        return userId;
    }

    private void SetCallerConsultant(Guid? consultantId, string roleName)
    {
        var claims = new List<Claim> { new("UserId", Guid.NewGuid().ToString()), new("RoleName", roleName) };
        if (consultantId.HasValue)
        {
            claims.Add(new Claim("ConsultantId", consultantId.Value.ToString()));
        }

        _sut.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")) },
        };
    }

    private static CreateInvoiceRequest BuildRequest(decimal discount) => new()
    {
        PatientId = Guid.NewGuid(),
        VisitId = Guid.NewGuid(),
        PatientName = "Test Patient",
        PatientUhid = "P-2026-000001",
        Items =
        [
            new CreateInvoiceLineItemRequest
            {
                BillingType = BillingType.Consultation,
                Quantity = 1,
                UnitPrice = 500,
                Discount = discount,
            },
        ],
        DiscountType = InvoiceDiscountType.Amount,
        DiscountValue = discount,
        DiscountReason = discount > 0 ? "Staff family" : null,
    };
}

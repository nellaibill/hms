using System.Security.Claims;
using FluentAssertions;
using FluentValidation;
using HMS.Modules.Pharmacy.Application;
using HMS.Modules.Pharmacy.Contracts;
using HMS.Modules.Pharmacy.Endpoints;
using HMS.Shared.Kernel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using Xunit;

namespace HMS.UnitTests.Modules.Pharmacy.Endpoints;

/// <summary>ADR-281: billing staff read the pharmacy's bills and reports in Accounts and Finance, and
/// see yesterday's and today's only unless they are an Admin or a Super Admin. Pharmacy staff keep every day.</summary>
public class PharmacyAccountsDatesTests
{
    private static readonly DateOnly Today = HospitalTimeZone.Today;

    private readonly IPharmacyReportService _reports = Substitute.For<IPharmacyReportService>();
    private readonly ISaleService _sales = Substitute.For<ISaleService>();

    private static ControllerContext SignedInAs(string loginType, string roleName, string permission) => new()
    {
        HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("LoginType", loginType), new Claim("RoleName", roleName), new Claim("Permission", permission)], "Test")),
        },
    };

    [Theory]
    [InlineData("receptionist", "Receptionist", "finance-billing.view", -1)]
    [InlineData("staff", "Admin", "finance-billing.view", -25)]
    [InlineData("superAdmin", "Super Admin", "finance-billing.view", -25)]
    [InlineData("pharmacist", "Pharmacist", "pharmacy.view", -25)]
    public async Task AMonthsCollectionsReport_StartsYesterdayForOtherBillingStaff(string loginType, string roleName, string permission, int expectedDay)
    {
        var sut = new ReportsController(_reports) { ControllerContext = SignedInAs(loginType, roleName, permission) };

        await sut.GetCollections(Today.AddDays(-25), Today, null, CancellationToken.None);

        await _reports.Received(1).GetCollectionsAsync(Today.AddDays(expectedDay), Today, null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task YesterdaysReport_OpensForAReceptionist()
    {
        var sut = new ReportsController(_reports) { ControllerContext = SignedInAs("receptionist", "Receptionist", "finance-billing.view") };

        await sut.GetDailySales(Today.AddDays(-1), Today.AddDays(-1), null, CancellationToken.None);

        await _reports.Received(1).GetDailySalesAsync(Today.AddDays(-1), Today.AddDays(-1), null, true, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AReportFromBeforeYesterday_IsRefusedToAReceptionist()
    {
        var sut = new ReportsController(_reports) { ControllerContext = SignedInAs("receptionist", "Receptionist", "finance-billing.view") };

        var result = await sut.GetDailySales(Today.AddDays(-2), Today.AddDays(-2), null, CancellationToken.None);

        result.Should().BeOfType<ForbidResult>();
        _reports.ReceivedCalls().Should().BeEmpty();
    }

    [Theory]
    [InlineData("receptionist", "Receptionist", "finance-billing.view", true)]
    [InlineData("staff", "Admin", "finance-billing.view", false)]
    [InlineData("pharmacist", "Pharmacist", "pharmacy.view", false)]
    public async Task TheBillAndReturnLists_StartYesterdayForOtherBillingStaff(string loginType, string roleName, string permission, bool sinceYesterday)
    {
        _sales.GetPagedAsync(Arg.Any<SaleListQuery>(), Arg.Any<CancellationToken>()).Returns(new PagedResult<SaleResponse>([], 1, 20, 0));
        _sales.GetReturnsPagedAsync(Arg.Any<SaleReturnListQuery>(), Arg.Any<CancellationToken>()).Returns(new PagedResult<SaleReturnResponse>([], 1, 20, 0));
        var sut = new SalesController(_sales, Substitute.For<IValidator<CreateSaleRequest>>(), Substitute.For<IValidator<CollectSalePaymentRequest>>(), Substitute.For<IValidator<CreateSaleReturnRequest>>())
        {
            ControllerContext = SignedInAs(loginType, roleName, permission),
        };
        DateOnly? expected = sinceYesterday ? Today.AddDays(-1) : null;

        // A search sends no dates, so that it covers every day.
        await sut.GetPaged(new SaleListQuery { Search = "Murugesan" }, CancellationToken.None);
        await sut.GetReturns(new SaleReturnListQuery { Search = "Murugesan" }, CancellationToken.None);

        await _sales.Received(1).GetPagedAsync(Arg.Is<SaleListQuery>(q => q.FromDate == expected), Arg.Any<CancellationToken>());
        await _sales.Received(1).GetReturnsPagedAsync(Arg.Is<SaleReturnListQuery>(q => q.FromDate == expected), Arg.Any<CancellationToken>());
    }
}

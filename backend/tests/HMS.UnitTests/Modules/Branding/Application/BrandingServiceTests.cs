using FluentAssertions;
using HMS.Modules.Branding.Application;
using HMS.Modules.Branding.Application.Abstractions;
using HMS.Modules.Branding.Contracts;
using HMS.Modules.Branding.Domain;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace HMS.UnitTests.Modules.Branding.Application;

public class BrandingServiceTests
{
    private readonly IBrandingRepository _repository = Substitute.For<IBrandingRepository>();
    private readonly IBrandingLogoStorage _logoStorage = Substitute.For<IBrandingLogoStorage>();
    private readonly BrandingService _sut;

    public BrandingServiceTests()
    {
        _sut = new BrandingService(_repository, _logoStorage, NullLogger<BrandingService>.Instance);

        _repository.GetAsync(Arg.Any<CancellationToken>())
            .Returns(BrandingSettings.CreateDefault("Hospital", "App", "Inter", "md", "md", "{}", "{}"));
        _logoStorage.SaveAsync(Arg.Any<string>(), Arg.Any<Stream>(), Arg.Any<CancellationToken>(), Arg.Any<string>())
            .Returns("uploads/branding/logo/fake.png");
    }

    [Theory]
    [InlineData(BrandingLogoSlots.Primary)]
    [InlineData(BrandingLogoSlots.Compact)]
    [InlineData(BrandingLogoSlots.Login)]
    [InlineData(BrandingLogoSlots.Print)]
    [InlineData(BrandingLogoSlots.Favicon)]
    public async Task UploadLogoAsync_SetsOnlyTheRequestedSlot(string slot)
    {
        _logoStorage.SaveAsync(Arg.Any<string>(), Arg.Any<Stream>(), Arg.Any<CancellationToken>(), slot)
            .Returns($"uploads/branding/{slot}/fake.png");

        var result = await UploadSmallPngAsync(slot);

        result.IsSuccess.Should().BeTrue();
        var urls = new Dictionary<string, string?>
        {
            [BrandingLogoSlots.Primary] = result.Value!.LogoUrl,
            [BrandingLogoSlots.Compact] = result.Value.CompactLogoUrl,
            [BrandingLogoSlots.Login] = result.Value.LoginLogoUrl,
            [BrandingLogoSlots.Print] = result.Value.PrintLogoUrl,
            [BrandingLogoSlots.Favicon] = result.Value.FaviconUrl,
        };
        urls[slot].Should().Be($"uploads/branding/{slot}/fake.png");
        urls.Where(pair => pair.Key != slot).Should().OnlyContain(pair => pair.Value == null);
    }

    [Fact]
    public async Task GetAsync_HidesEveryOptionalReportUntilOneIsTurnedOn()
    {
        var response = await _sut.GetAsync(CancellationToken.None);

        response.ReportVisibility.VisibleReports.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateReportVisibilityAsync_AcceptsTheBillListAndApprovalQueueTabs()
    {
        // ADR-151: Recent Bills, All Invoices and the two approval queues are switched here too.
        var result = await _sut.UpdateReportVisibilityAsync(
            new ReportVisibilitySettings { VisibleReports = [AccountsReportKeys.DiscountRequests, AccountsReportKeys.RecentBills, AccountsReportKeys.AllInvoices, AccountsReportKeys.CancellationRequests] },
            actorId: null,
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.ReportVisibility.VisibleReports.Should().Equal(
            AccountsReportKeys.RecentBills, AccountsReportKeys.AllInvoices, AccountsReportKeys.CancellationRequests, AccountsReportKeys.DiscountRequests);
    }

    [Fact]
    public async Task UpdateReportVisibilityAsync_StoresTheReportsOnceEachInCatalogOrder()
    {
        var result = await _sut.UpdateReportVisibilityAsync(
            new ReportVisibilitySettings { VisibleReports = [AccountsReportKeys.Pharmacy, AccountsReportKeys.IncomeExpense, AccountsReportKeys.Pharmacy] },
            actorId: null,
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.ReportVisibility.VisibleReports.Should().Equal(AccountsReportKeys.IncomeExpense, AccountsReportKeys.Pharmacy);
        (await _sut.GetAsync(CancellationToken.None)).ReportVisibility.VisibleReports
            .Should().Equal(AccountsReportKeys.IncomeExpense, AccountsReportKeys.Pharmacy);
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateReportVisibilityAsync_AnEmptyListHidesEveryReportAgain()
    {
        await _sut.UpdateReportVisibilityAsync(new ReportVisibilitySettings { VisibleReports = [AccountsReportKeys.Laboratory] }, null, CancellationToken.None);

        var result = await _sut.UpdateReportVisibilityAsync(new ReportVisibilitySettings(), null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.ReportVisibility.VisibleReports.Should().BeEmpty();
    }

    [Theory]
    [InlineData("opReport")] // OP Report always shows — it isn't a switchable report.
    [InlineData("collectionSummary")] // Collection Summary always shows too.
    [InlineData("Laboratory")] // keys are case-sensitive, like every other Branding catalog
    public async Task UpdateReportVisibilityAsync_RejectsAKeyThatIsNotASwitchableReport(string key)
    {
        var result = await _sut.UpdateReportVisibilityAsync(
            new ReportVisibilitySettings { VisibleReports = [AccountsReportKeys.Radiology, key] },
            actorId: null,
            CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BrandingErrorCodes.InvalidReportVisibility);
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetAsync_ShowsTheReceptionistNoReferenceDataUntilOneIsSwitchedOn()
    {
        var response = await _sut.GetAsync(CancellationToken.None);

        response.ReceptionistAccess.VisibleReferenceData.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateReceptionistAccessAsync_StoresTheKeysOnceEachSorted()
    {
        var result = await _sut.UpdateReceptionistAccessAsync(
            new ReceptionistAccessSettings { VisibleReferenceData = ["price-list", "department", "price-list", "diagnostic-categories"] },
            actorId: null,
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.ReceptionistAccess.VisibleReferenceData.Should().Equal("department", "diagnostic-categories", "price-list");
        (await _sut.GetAsync(CancellationToken.None)).ReceptionistAccess.VisibleReferenceData
            .Should().Equal("department", "diagnostic-categories", "price-list");
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateReceptionistAccessAsync_AnEmptyListHidesSettingsFromTheReceptionistAgain()
    {
        await _sut.UpdateReceptionistAccessAsync(new ReceptionistAccessSettings { VisibleReferenceData = ["price-list"] }, null, CancellationToken.None);

        var result = await _sut.UpdateReceptionistAccessAsync(new ReceptionistAccessSettings(), null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.ReceptionistAccess.VisibleReferenceData.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateReceptionistAccessAsync_LeavesReportVisibilityAsItWas()
    {
        await _sut.UpdateReportVisibilityAsync(new ReportVisibilitySettings { VisibleReports = [AccountsReportKeys.Laboratory] }, null, CancellationToken.None);

        var result = await _sut.UpdateReceptionistAccessAsync(new ReceptionistAccessSettings { VisibleReferenceData = ["price-list"] }, null, CancellationToken.None);

        result.Value!.ReportVisibility.VisibleReports.Should().Equal(AccountsReportKeys.Laboratory);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Price-List")] // keys start lower-case, like the web app's
    [InlineData("price list")]
    [InlineData("../settings")]
    public async Task UpdateReceptionistAccessAsync_RejectsABadlyFormedKey(string key)
    {
        var result = await _sut.UpdateReceptionistAccessAsync(
            new ReceptionistAccessSettings { VisibleReferenceData = ["price-list", key] },
            actorId: null,
            CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BrandingErrorCodes.InvalidReceptionistAccess);
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateReceptionistAccessAsync_RejectsMoreKeysThanTheHubCouldList()
    {
        var keys = Enumerable.Range(0, ReferenceDataKeys.MaxCount + 1).Select(i => $"card{i}").ToList();

        var result = await _sut.UpdateReceptionistAccessAsync(new ReceptionistAccessSettings { VisibleReferenceData = keys }, null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BrandingErrorCodes.InvalidReceptionistAccess);
    }

    [Fact]
    public async Task UploadLogoAsync_RejectsAnUnknownSlot()
    {
        var result = await UploadSmallPngAsync("banner");

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BrandingErrorCodes.InvalidLogoSlot);
        await _logoStorage.DidNotReceiveWithAnyArgs().SaveAsync(default!, default!, default, default!);
    }

    [Fact]
    public async Task RemoveLogoAsync_ClearsOnlyThatSlot()
    {
        await UploadSmallPngAsync(BrandingLogoSlots.Primary);
        await UploadSmallPngAsync(BrandingLogoSlots.Print);

        var result = await _sut.RemoveLogoAsync(BrandingLogoSlots.Print, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.PrintLogoUrl.Should().BeNull();
        result.Value.LogoUrl.Should().NotBeNull();
    }

    [Fact]
    public async Task UploadLogoAsync_DeletesTheSlotsPreviousFile_AfterSaving()
    {
        _logoStorage.SaveAsync(Arg.Any<string>(), Arg.Any<Stream>(), Arg.Any<CancellationToken>(), BrandingLogoSlots.Login)
            .Returns("uploads/Tenant/t/branding/login/first.png", "uploads/Tenant/t/branding/login/second.png");

        await UploadSmallPngAsync(BrandingLogoSlots.Login);
        var result = await UploadSmallPngAsync(BrandingLogoSlots.Login);

        result.Value!.LoginLogoUrl.Should().Be("uploads/Tenant/t/branding/login/second.png");
        await _logoStorage.Received(1).DeleteAsync("uploads/Tenant/t/branding/login/first.png", Arg.Any<CancellationToken>());
        await _logoStorage.DidNotReceive().DeleteAsync("uploads/Tenant/t/branding/login/second.png", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RemoveLogoAsync_DeletesTheRemovedFile()
    {
        _logoStorage.SaveAsync(Arg.Any<string>(), Arg.Any<Stream>(), Arg.Any<CancellationToken>(), BrandingLogoSlots.Print)
            .Returns("uploads/Tenant/t/branding/print/logo.png");
        await UploadSmallPngAsync(BrandingLogoSlots.Print);

        await _sut.RemoveLogoAsync(BrandingLogoSlots.Print, actorId: null, CancellationToken.None);

        await _logoStorage.Received(1).DeleteAsync("uploads/Tenant/t/branding/print/logo.png", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RemoveLogoAsync_RejectsAnUnknownSlot()
    {
        var result = await _sut.RemoveLogoAsync("banner", actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BrandingErrorCodes.InvalidLogoSlot);
    }

    [Fact]
    public async Task UpdateAsync_PersistsLogoDisplaySettings()
    {
        var display = new LogoDisplaySettings
        {
            UsePrimaryAsFallback = false,
            Slots = new() { [BrandingLogoSlots.Primary] = new LogoSlotDisplay { Width = 180, Height = 48, Fit = "cover" } },
        };

        var result = await _sut.UpdateAsync(ValidRequest() with { LogoDisplay = display }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.LogoDisplay.UsePrimaryAsFallback.Should().BeFalse();
        result.Value.LogoDisplay.Slots[BrandingLogoSlots.Primary].Should().Be(new LogoSlotDisplay { Width = 180, Height = 48, Fit = "cover" });
    }

    [Fact]
    public async Task UpdateAsync_WithoutLogoDisplay_ReturnsDefaults()
    {
        var result = await _sut.UpdateAsync(ValidRequest(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.LogoDisplay.UsePrimaryAsFallback.Should().BeTrue();
    }

    [Theory]
    [InlineData("banner", 180, 40, "contain")]
    [InlineData(BrandingLogoSlots.Primary, 180, 4, "contain")]
    [InlineData(BrandingLogoSlots.Primary, 180, 999, "contain")]
    [InlineData(BrandingLogoSlots.Primary, 4, 40, "contain")]
    [InlineData(BrandingLogoSlots.Primary, 5000, 40, "contain")]
    [InlineData(BrandingLogoSlots.Primary, 180, 40, "stretch")]
    public async Task UpdateAsync_RejectsInvalidLogoDisplay(string slot, int width, int height, string fit)
    {
        var display = new LogoDisplaySettings { Slots = new() { [slot] = new LogoSlotDisplay { Width = width, Height = height, Fit = fit } } };

        var result = await _sut.UpdateAsync(ValidRequest() with { LogoDisplay = display }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BrandingErrorCodes.InvalidLogoDisplay);
    }

    [Fact]
    public async Task UpdateAsync_WithoutPrintSettings_ReturnsTheA4PortraitDefault()
    {
        var result = await _sut.UpdateAsync(ValidRequest(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.PrintSettings.Default.Should().Be(new PrintPageSetup { PaperSize = "A4", Orientation = "portrait", MarginMm = 12 });
        result.Value.PrintSettings.Documents.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateAsync_PersistsPrintSettings_AndAnOlderClientLeavesThemAlone()
    {
        var print = new PrintSettings
        {
            Default = new PrintPageSetup { PaperSize = PrintPaperSizes.A3, Orientation = PrintOrientations.Landscape, MarginMm = 8 },
            Documents = new()
            {
                [PrintDocumentTypes.Invoice] = new PrintDocumentSetup { PaperSize = PrintPaperSizes.A5 },
            },
        };

        await _sut.UpdateAsync(ValidRequest() with { PrintSettings = print }, actorId: null, CancellationToken.None);
        // A client that predates print settings sends none — the stored ones must survive it.
        var result = await _sut.UpdateAsync(ValidRequest(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.PrintSettings.Default.Should().Be(print.Default);
        result.Value.PrintSettings.Documents.Should().ContainKey(PrintDocumentTypes.Invoice)
            .WhoseValue.Should().Be(new PrintDocumentSetup { PaperSize = PrintPaperSizes.A5, Orientation = null });
    }

    [Theory]
    [InlineData("A6", "portrait", 12, null, null)]
    [InlineData("a4", "portrait", 12, null, null)]
    [InlineData("A4", "sideways", 12, null, null)]
    [InlineData("A4", "portrait", -1, null, null)]
    [InlineData("A4", "portrait", 41, null, null)]
    [InlineData("A4", "portrait", 12, "dischargeCard", "A4")]
    [InlineData("A4", "portrait", 12, PrintDocumentTypes.LabReport, "Tabloid")]
    public async Task UpdateAsync_RejectsInvalidPrintSettings(string paperSize, string orientation, int marginMm, string? document, string? documentPaperSize)
    {
        var print = new PrintSettings
        {
            Default = new PrintPageSetup { PaperSize = paperSize, Orientation = orientation, MarginMm = marginMm },
            Documents = document is null ? new() : new() { [document] = new PrintDocumentSetup { PaperSize = documentPaperSize } },
        };

        var result = await _sut.UpdateAsync(ValidRequest() with { PrintSettings = print }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BrandingErrorCodes.InvalidPrintSettings);
    }

    [Fact]
    public async Task UpdateAsync_RejectsAnInvalidDocumentOrientation()
    {
        var print = new PrintSettings
        {
            Documents = new() { [PrintDocumentTypes.Report] = new PrintDocumentSetup { Orientation = "upside-down" } },
        };

        var result = await _sut.UpdateAsync(ValidRequest() with { PrintSettings = print }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BrandingErrorCodes.InvalidPrintSettings);
    }

    private static UpdateBrandingRequest ValidRequest() => new()
    {
        HospitalName = "Hospital",
        AppTitle = "App",
        FontFamily = "Inter",
        FontSizeScale = "md",
        IconSizeScale = "md",
    };

    private async Task<HMS.Shared.Kernel.Result<BrandingResponse>> UploadSmallPngAsync(string slot)
    {
        using var image = new Image<Rgba32>(64, 64);
        using var bytes = new MemoryStream();
        image.SaveAsPng(bytes);
        bytes.Position = 0;
        return await _sut.UploadLogoAsync(slot, bytes, "logo.png", bytes.Length, actorId: null, CancellationToken.None);
    }

    [Fact]
    public async Task UploadLogoAsync_DownscalesAnOversizedRasterImage()
    {
        using var original = new Image<Rgba32>(1000, 800);
        using var originalBytes = new MemoryStream();
        original.SaveAsPng(originalBytes);
        originalBytes.Position = 0;

        var storedBytes = await CaptureStoredBytesAsync(originalBytes, originalBytes.Length);

        using var stored = Image.Load(storedBytes);
        stored.Width.Should().BeLessThanOrEqualTo(512);
        stored.Height.Should().BeLessThanOrEqualTo(512);
        // Longer edge (width, 1000x800) should land exactly on the cap; aspect ratio preserved.
        stored.Width.Should().Be(512);
        stored.Height.Should().Be(410);
    }

    [Fact]
    public async Task UploadLogoAsync_StoresAnAlreadySmallRasterImageUnchanged()
    {
        using var original = new Image<Rgba32>(100, 60);
        using var originalBytes = new MemoryStream();
        original.SaveAsPng(originalBytes);
        var originalArray = originalBytes.ToArray();
        originalBytes.Position = 0;

        var storedBytes = await CaptureStoredBytesAsync(originalBytes, originalArray.Length);

        storedBytes.Should().Equal(originalArray);
    }

    private async Task<byte[]> CaptureStoredBytesAsync(Stream content, long length)
    {
        byte[]? storedBytes = null;
        _logoStorage.SaveAsync(Arg.Any<string>(), Arg.Do<Stream>(s => storedBytes = ReadAll(s)), Arg.Any<CancellationToken>(), Arg.Any<string>())
            .Returns("uploads/branding/logo/fake.png");

        var result = await _sut.UploadLogoAsync(BrandingLogoSlots.Primary, content, "logo.png", length, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        storedBytes.Should().NotBeNull();
        return storedBytes!;
    }

    [Fact]
    public async Task UploadLogoAsync_AcceptsACleanSvg()
    {
        var result = await UploadSvgAsync("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><circle cx=\"5\" cy=\"5\" r=\"4\" /></svg>");

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task UploadLogoAsync_RejectsAnSvgContainingAScriptElement()
    {
        var result = await UploadSvgAsync("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>");

        result.IsSuccess.Should().BeFalse();
    }

    [Fact]
    public async Task UploadLogoAsync_RejectsAnSvgContainingAnEventHandlerAttribute()
    {
        // Never contained the literal "<script" the old string-matching check looked for —
        // this is exactly the bypass class ADR-075 closed.
        var result = await UploadSvgAsync("<svg xmlns=\"http://www.w3.org/2000/svg\" onload=\"alert(1)\"><rect width=\"1\" height=\"1\" /></svg>");

        result.IsSuccess.Should().BeFalse();
    }

    [Fact]
    public async Task UploadLogoAsync_RejectsAnSvgContainingAForeignObject()
    {
        var result = await UploadSvgAsync("<svg xmlns=\"http://www.w3.org/2000/svg\"><foreignObject><body xmlns=\"http://www.w3.org/1999/xhtml\">html</body></foreignObject></svg>");

        result.IsSuccess.Should().BeFalse();
    }

    [Fact]
    public async Task UploadLogoAsync_RejectsAnSvgContainingAJavascriptUri()
    {
        var result = await UploadSvgAsync("<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\"><a xlink:href=\"javascript:alert(1)\"><rect width=\"1\" height=\"1\" /></a></svg>");

        result.IsSuccess.Should().BeFalse();
    }

    [Fact]
    public async Task UploadLogoAsync_RejectsMalformedSvgMarkup()
    {
        var result = await UploadSvgAsync("<svg xmlns=\"http://www.w3.org/2000/svg\"><rect></svg>");

        result.IsSuccess.Should().BeFalse();
    }

    [Fact]
    public async Task UploadLogoAsync_RejectsAnSvgWithADoctype()
    {
        var result = await UploadSvgAsync("<?xml version=\"1.0\"?><!DOCTYPE svg [<!ENTITY x \"x\">]><svg xmlns=\"http://www.w3.org/2000/svg\"><rect width=\"1\" height=\"1\" /></svg>");

        result.IsSuccess.Should().BeFalse();
    }

    private async Task<HMS.Shared.Kernel.Result<HMS.Modules.Branding.Contracts.BrandingResponse>> UploadSvgAsync(string svgMarkup)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(svgMarkup);
        using var content = new MemoryStream(bytes);
        return await _sut.UploadLogoAsync(BrandingLogoSlots.Primary, content, "logo.svg", bytes.Length, actorId: null, CancellationToken.None);
    }

    private static byte[] ReadAll(Stream stream)
    {
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}

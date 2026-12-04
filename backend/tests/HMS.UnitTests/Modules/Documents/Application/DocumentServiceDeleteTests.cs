using FluentAssertions;
using HMS.Modules.Documents.Application;
using HMS.Modules.Documents.Application.Abstractions;
using HMS.Modules.Documents.Application.Indexing;
using HMS.Modules.Documents.Application.Security;
using HMS.Modules.Documents.Contracts;
using HMS.Modules.Documents.Domain;
using HMS.Shared.Infrastructure.Ai;
using HMS.Shared.Kernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace HMS.UnitTests.Modules.Documents.Application;

/// <summary>ADR-178: a caller held to their own uploads (a doctor deleting from the OPD
/// consultation) may delete only a document they uploaded; anyone else with a delete
/// permission may delete any document they can write.</summary>
public class DocumentServiceDeleteTests
{
    private readonly IDocumentRepository _repository = Substitute.For<IDocumentRepository>();
    private readonly IDocumentAccessPolicy _accessPolicy = Substitute.For<IDocumentAccessPolicy>();
    private readonly DocumentService _sut;
    private readonly Guid _uploaderId = Guid.NewGuid();
    private readonly Document _document;

    public DocumentServiceDeleteTests()
    {
        _accessPolicy.CanWrite(Arg.Any<DocumentActor>(), Arg.Any<DocumentOwnerType>()).Returns(true);
        _document = Document.Create(
            DocumentOwnerType.Patient,
            Guid.NewGuid(),
            DocumentType.ConsultationForm,
            DocumentClassification.Internal,
            "patients/p/form.pdf",
            "form.pdf",
            "application/pdf",
            100,
            "checksum",
            _uploaderId);
        _repository.GetByIdAsync(_document.Id, Arg.Any<CancellationToken>()).Returns(_document);

        var tenantContext = Substitute.For<ITenantContext>();
        _sut = new DocumentService(
            _repository,
            Substitute.For<IDocumentChunkRepository>(),
            Substitute.For<IDocumentIndexer>(),
            Substitute.For<IDocumentChunkEmbedder>(),
            Substitute.For<IAiEmbeddingProvider>(),
            Substitute.For<IDocumentFileStorage>(),
            _accessPolicy,
            Substitute.For<IDocumentScanQueue>(),
            [],
            tenantContext,
            new ConfigurationBuilder().Build(),
            NullLogger<DocumentService>.Instance);
    }

    [Fact]
    public async Task DeleteAsync_OwnUploadsOnly_DeletesTheCallersOwnUpload()
    {
        var result = await _sut.DeleteAsync(_document.Id, new DocumentActor(_uploaderId, "doctor", OwnUploadsOnly: true), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        _document.IsDeleted.Should().BeTrue();
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteAsync_OwnUploadsOnly_RefusesSomeoneElsesUpload()
    {
        var result = await _sut.DeleteAsync(_document.Id, new DocumentActor(Guid.NewGuid(), "doctor", OwnUploadsOnly: true), CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(DocumentErrorCodes.Forbidden);
        _document.IsDeleted.Should().BeFalse();
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteAsync_WithADeletePermission_DeletesAnyonesUpload()
    {
        var result = await _sut.DeleteAsync(_document.Id, new DocumentActor(Guid.NewGuid(), "superAdmin"), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        _document.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task DeleteAsync_ReceptionistWithADeletePermission_CannotDeleteAConsultationUpload()
    {
        var result = await _sut.DeleteAsync(_document.Id, new DocumentActor(_uploaderId, "receptionist"), CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(DocumentErrorCodes.Forbidden);
        _document.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task DeleteAsync_ReceptionistWithADeletePermission_CanStillDeleteOtherPatientDocuments()
    {
        var idProof = Document.Create(
            DocumentOwnerType.Patient, Guid.NewGuid(), DocumentType.IdProof, DocumentClassification.Internal,
            "patients/p/id.png", "id.png", "image/png", 100, "checksum", Guid.NewGuid());
        _repository.GetByIdAsync(idProof.Id, Arg.Any<CancellationToken>()).Returns(idProof);

        var result = await _sut.DeleteAsync(idProof.Id, new DocumentActor(Guid.NewGuid(), "receptionist"), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }
}

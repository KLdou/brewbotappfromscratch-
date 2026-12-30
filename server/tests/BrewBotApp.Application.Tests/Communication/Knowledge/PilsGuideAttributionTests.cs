using BrewBotApp.Application.Communication.Knowledge;
using Xunit;

namespace BrewBotApp.Application.Tests.Communication.Knowledge;

public sealed class PilsGuideAttributionTests
{
    private const string expectedUrl3B =
        "https://www.bjcp.org/style/2021/3/3B/czech-premium-pale-lager/";
    private const string expectedUrl5D = "https://www.bjcp.org/style/2021/5/5D/german-pils/";

    private static readonly Guid sampleVersionId = Guid.Parse(
        "11111111-2222-3333-4444-555555555555"
    );
    private static readonly Guid otherVersionId = Guid.Parse(
        "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee"
    );
    private static readonly Guid ownerUserId = Guid.Parse("22222222-3333-4444-5555-666666666666");
    private static readonly Guid otherUserId = Guid.Parse("77777777-8888-9999-aaaa-bbbbbbbbbbbb");
    private static readonly Guid messageId = Guid.Parse("33333333-4444-5555-6666-777777777777");
    private static readonly Guid otherMessageId = Guid.Parse(
        "99999999-aaaa-bbbb-cccc-dddddddddddd"
    );

    [Fact]
    public void Create_WithActualGuideBytesAndPinnedMetadata_SucceedsAndDoesNotRetainCallerBuffer()
    {
        var bytes = ReadActualPilsGuideBytes();
        var service = PilsGuideAttributionService.Create(
            PilsGuideAttributionTests.sampleVersionId,
            PilsGuideAttributionService.ExpectedRelativePath,
            PilsGuideAttributionService.ExpectedGitRevision,
            bytes
        );

        Array.Fill(bytes, (byte)'X');

        Assert.Equal(PilsGuideAttributionTests.sampleVersionId, service.DocumentVersionId);
        Assert.Equal(PilsGuideAttributionService.ExpectedRelativePath, service.RelativePath);
        Assert.Equal(PilsGuideAttributionService.ExpectedGitRevision, service.GitRevision);
        Assert.Equal(PilsGuideAttributionService.ExpectedContentSha256, service.ContentSha256);

        var answer = service.AnswerStyleIbuQuery(
            new StyleIbuGuideQuery(
                GuideQueryIntent.GeneralStyleIbu,
                PilsStyleTarget.GermanPils5D,
                25m
            )
        );
        Assert.Equal(GuideAnswerStatus.Supported, answer.Status);
        var citation = Assert.Single(answer.Citations);
        Assert.Equal(expectedUrl5D, citation.OfficialUrl);
    }

    [Fact]
    public void Create_RejectsEmptyVersionIdWrongMetadataAndTamperedBytes()
    {
        var actualBytes = ReadActualPilsGuideBytes();

        Assert.Throws<ArgumentException>(() =>
            PilsGuideAttributionService.Create(
                Guid.Empty,
                PilsGuideAttributionService.ExpectedRelativePath,
                PilsGuideAttributionService.ExpectedGitRevision,
                actualBytes
            )
        );

        Assert.Throws<ArgumentException>(() =>
            PilsGuideAttributionService.Create(
                PilsGuideAttributionTests.sampleVersionId,
                "docs/knowledge/other.md",
                PilsGuideAttributionService.ExpectedGitRevision,
                actualBytes
            )
        );

        Assert.Throws<ArgumentException>(() =>
            PilsGuideAttributionService.Create(
                PilsGuideAttributionTests.sampleVersionId,
                PilsGuideAttributionService.ExpectedRelativePath,
                "0000000000000000000000000000000000000000",
                actualBytes
            )
        );

        Assert.Throws<ArgumentException>(() =>
            PilsGuideAttributionService.Create(
                PilsGuideAttributionTests.sampleVersionId,
                PilsGuideAttributionService.ExpectedRelativePath,
                PilsGuideAttributionService.ExpectedGitRevision,
                ReadOnlySpan<byte>.Empty
            )
        );

        var tamperedSingleByte = (byte[])actualBytes.Clone();
        tamperedSingleByte[0] ^= 0x01;
        Assert.Throws<ArgumentException>(() =>
            PilsGuideAttributionService.Create(
                PilsGuideAttributionTests.sampleVersionId,
                PilsGuideAttributionService.ExpectedRelativePath,
                PilsGuideAttributionService.ExpectedGitRevision,
                tamperedSingleByte
            )
        );

        var tamperedAppended = new byte[actualBytes.Length + 1];
        Buffer.BlockCopy(actualBytes, 0, tamperedAppended, 0, actualBytes.Length);
        tamperedAppended[^1] = (byte)'\n';
        Assert.Throws<ArgumentException>(() =>
            PilsGuideAttributionService.Create(
                PilsGuideAttributionTests.sampleVersionId,
                PilsGuideAttributionService.ExpectedRelativePath,
                PilsGuideAttributionService.ExpectedGitRevision,
                tamperedAppended
            )
        );
    }

    [Theory]
    [InlineData(22, true)]
    [InlineData(25, true)]
    [InlineData(40, true)]
    [InlineData(21.9, false)]
    [InlineData(40.1, false)]
    public void AnswerStyleIbuQuery_GermanPils5D_ChecksInclusiveRangeAndCitesOnly5D(
        double ibuValue,
        bool expectedInRange
    )
    {
        var service = CreateVerifiedService();
        var ibu = (decimal)ibuValue;

        var answer = service.AnswerStyleIbuQuery(
            new StyleIbuGuideQuery(
                GuideQueryIntent.GeneralStyleIbu,
                PilsStyleTarget.GermanPils5D,
                ibu
            )
        );

        Assert.Equal(GuideAnswerStatus.Supported, answer.Status);
        Assert.False(answer.IsComparisonInference);
        Assert.Contains("22–40 IBU", answer.Text);
        Assert.Contains(expectedUrl5D, answer.Text);
        Assert.DoesNotContain(expectedUrl3B, answer.Text);

        if (expectedInRange)
        {
            Assert.Contains("попадает", answer.Text, StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            Assert.Contains("не попадает", answer.Text, StringComparison.OrdinalIgnoreCase);
        }

        var source = Assert.Single(answer.Sources);
        Assert.Equal(0, source.Position);
        Assert.Equal(AnswerSourceKind.Markdown, source.Kind);
        Assert.Equal(PilsGuideAttributionTests.sampleVersionId, source.DocumentVersionId);
        Assert.Null(source.ChunkId);
        Assert.Equal(PilsGuideAttributionService.LocatorPils5D, source.Locator);
        Assert.False(string.IsNullOrWhiteSpace(source.ClaimLabel));

        var citation = Assert.Single(answer.Citations);
        Assert.Equal(0, citation.Position);
        Assert.Equal(PilsGuideAttributionService.LocatorPils5D, citation.Locator);
        Assert.Equal(expectedUrl5D, citation.OfficialUrl);
    }

    [Theory]
    [InlineData(30, true)]
    [InlineData(35, true)]
    [InlineData(45, true)]
    [InlineData(25, false)]
    [InlineData(29.9, false)]
    [InlineData(45.1, false)]
    public void AnswerStyleIbuQuery_CzechPremiumPaleLager3B_ChecksInclusiveRangeAndCitesOnly3B(
        double ibuValue,
        bool expectedInRange
    )
    {
        var service = CreateVerifiedService();
        var ibu = (decimal)ibuValue;

        var answer = service.AnswerStyleIbuQuery(
            new StyleIbuGuideQuery(
                GuideQueryIntent.GeneralStyleIbu,
                PilsStyleTarget.CzechPremiumPaleLager3B,
                ibu
            )
        );

        Assert.Equal(GuideAnswerStatus.Supported, answer.Status);
        Assert.False(answer.IsComparisonInference);
        Assert.Contains("30–45 IBU", answer.Text);
        Assert.Contains(expectedUrl3B, answer.Text);
        Assert.DoesNotContain(expectedUrl5D, answer.Text);

        if (expectedInRange)
        {
            Assert.Contains("попадает", answer.Text, StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            Assert.Contains("не попадает", answer.Text, StringComparison.OrdinalIgnoreCase);
        }

        var source = Assert.Single(answer.Sources);
        Assert.Equal(0, source.Position);
        Assert.Equal(AnswerSourceKind.Markdown, source.Kind);
        Assert.Equal(PilsGuideAttributionTests.sampleVersionId, source.DocumentVersionId);
        Assert.Null(source.ChunkId);
        Assert.Equal(PilsGuideAttributionService.LocatorPils3B, source.Locator);
        Assert.False(string.IsNullOrWhiteSpace(source.ClaimLabel));

        var citation = Assert.Single(answer.Citations);
        Assert.Equal(0, citation.Position);
        Assert.Equal(PilsGuideAttributionService.LocatorPils3B, citation.Locator);
        Assert.Equal(expectedUrl3B, citation.OfficialUrl);
    }

    [Fact]
    public void AnswerStyleIbuQuery_CompareAt35Ibu_CitesBothInDeterministicOrderLabelsInferenceAndDoesNotChooseStyle()
    {
        var service = CreateVerifiedService();

        var answer = service.AnswerStyleIbuQuery(
            new StyleIbuGuideQuery(
                GuideQueryIntent.GeneralStyleIbu,
                PilsStyleTarget.Compare3BAnd5D,
                35m
            )
        );

        Assert.Equal(GuideAnswerStatus.Supported, answer.Status);
        Assert.True(answer.IsComparisonInference);
        Assert.Contains("Вывод (сравнение)", answer.Text);
        Assert.Contains("оба диапазона", answer.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("недостаточно", answer.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(expectedUrl3B, answer.Text);
        Assert.Contains(expectedUrl5D, answer.Text);

        Assert.Equal(2, answer.Sources.Count);
        Assert.Equal(0, answer.Sources[0].Position);
        Assert.Equal(PilsGuideAttributionService.LocatorPils3B, answer.Sources[0].Locator);
        Assert.Equal(AnswerSourceKind.Markdown, answer.Sources[0].Kind);
        Assert.Equal(
            PilsGuideAttributionTests.sampleVersionId,
            answer.Sources[0].DocumentVersionId
        );
        Assert.Null(answer.Sources[0].ChunkId);

        Assert.Equal(1, answer.Sources[1].Position);
        Assert.Equal(PilsGuideAttributionService.LocatorPils5D, answer.Sources[1].Locator);
        Assert.Equal(AnswerSourceKind.Markdown, answer.Sources[1].Kind);
        Assert.Equal(
            PilsGuideAttributionTests.sampleVersionId,
            answer.Sources[1].DocumentVersionId
        );
        Assert.Null(answer.Sources[1].ChunkId);

        Assert.Equal(2, answer.Citations.Count);
        Assert.Equal(expectedUrl3B, answer.Citations[0].OfficialUrl);
        Assert.Equal(expectedUrl5D, answer.Citations[1].OfficialUrl);
    }

    [Fact]
    public void AnswerStyleIbuQuery_CompareAt25IbuAndWithoutIbu_CitesBothAndAvoidsChoosingStyleByIbuAlone()
    {
        var service = CreateVerifiedService();

        var answer25 = service.AnswerStyleIbuQuery(
            new StyleIbuGuideQuery(
                GuideQueryIntent.GeneralStyleIbu,
                PilsStyleTarget.Compare3BAnd5D,
                25m
            )
        );
        Assert.Equal(GuideAnswerStatus.Supported, answer25.Status);
        Assert.True(answer25.IsComparisonInference);
        Assert.Contains("Вывод (сравнение)", answer25.Text);
        Assert.Contains("5D", answer25.Text);
        Assert.Contains("3B", answer25.Text);
        Assert.Contains("недостаточно", answer25.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, answer25.Sources.Count);
        Assert.Equal(2, answer25.Citations.Count);

        var answerNoIbu = service.AnswerStyleIbuQuery(
            new StyleIbuGuideQuery(
                GuideQueryIntent.GeneralStyleIbu,
                PilsStyleTarget.Compare3BAnd5D,
                null
            )
        );
        Assert.Equal(GuideAnswerStatus.Supported, answerNoIbu.Status);
        Assert.True(answerNoIbu.IsComparisonInference);
        Assert.Contains("30–45 IBU", answerNoIbu.Text);
        Assert.Contains("22–40 IBU", answerNoIbu.Text);
        Assert.Equal(2, answerNoIbu.Sources.Count);

        var answer42 = service.AnswerStyleIbuQuery(
            new StyleIbuGuideQuery(
                GuideQueryIntent.GeneralStyleIbu,
                PilsStyleTarget.Compare3BAnd5D,
                42m
            )
        );
        Assert.Equal(GuideAnswerStatus.Supported, answer42.Status);
        Assert.True(answer42.IsComparisonInference);
        Assert.Contains("попадает в ориентир 3B", answer42.Text);
        Assert.Contains("не попадает в ориентир 5D", answer42.Text);

        var answer18 = service.AnswerStyleIbuQuery(
            new StyleIbuGuideQuery(
                GuideQueryIntent.GeneralStyleIbu,
                PilsStyleTarget.Compare3BAnd5D,
                18m
            )
        );
        Assert.Equal(GuideAnswerStatus.Supported, answer18.Status);
        Assert.True(answer18.IsComparisonInference);
        Assert.Contains("не попадает ни в ориентир 3B", answer18.Text);
    }

    [Fact]
    public void AnswerStyleIbuQuery_SingleStyleWithoutIbu_ReturnsSectionProseAndSingleLink()
    {
        var service = CreateVerifiedService();

        var answer3B = service.AnswerStyleIbuQuery(
            new StyleIbuGuideQuery(
                GuideQueryIntent.GeneralStyleIbu,
                PilsStyleTarget.CzechPremiumPaleLager3B,
                null
            )
        );
        Assert.Equal(GuideAnswerStatus.Supported, answer3B.Status);
        Assert.Contains("30–45 IBU", answer3B.Text);
        Assert.Contains(expectedUrl3B, answer3B.Text);
        Assert.DoesNotContain(expectedUrl5D, answer3B.Text);
        Assert.Single(answer3B.Sources);

        var answer5D = service.AnswerStyleIbuQuery(
            new StyleIbuGuideQuery(
                GuideQueryIntent.GeneralStyleIbu,
                PilsStyleTarget.GermanPils5D,
                null
            )
        );
        Assert.Equal(GuideAnswerStatus.Supported, answer5D.Status);
        Assert.Contains("22–40 IBU", answer5D.Text);
        Assert.Contains(expectedUrl5D, answer5D.Text);
        Assert.DoesNotContain(expectedUrl3B, answer5D.Text);
        Assert.Single(answer5D.Sources);
    }

    [Fact]
    public void AnswerStyleIbuQuery_NegativeIbu_ThrowsArgumentOutOfRangeException()
    {
        var service = CreateVerifiedService();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            service.AnswerStyleIbuQuery(
                new StyleIbuGuideQuery(
                    GuideQueryIntent.GeneralStyleIbu,
                    PilsStyleTarget.GermanPils5D,
                    -0.1m
                )
            )
        );
    }

    [Theory]
    [InlineData(GuideQueryIntent.Unknown, PilsStyleTarget.GermanPils5D)]
    [InlineData(GuideQueryIntent.PersonalBrewData, PilsStyleTarget.GermanPils5D)]
    [InlineData(GuideQueryIntent.RecipeCalculation, PilsStyleTarget.CzechPremiumPaleLager3B)]
    [InlineData(GuideQueryIntent.WaterChemistry, PilsStyleTarget.Compare3BAnd5D)]
    [InlineData(GuideQueryIntent.GeneralStyleIbu, PilsStyleTarget.Unknown)]
    [InlineData((GuideQueryIntent)999, PilsStyleTarget.GermanPils5D)]
    [InlineData(GuideQueryIntent.GeneralStyleIbu, (PilsStyleTarget)999)]
    public void AnswerStyleIbuQuery_UnsupportedIntentOrStyle_ReturnsUnsupportedWithNoSourcesOrLinks(
        GuideQueryIntent intent,
        PilsStyleTarget target
    )
    {
        var service = CreateVerifiedService();

        var answer = service.AnswerStyleIbuQuery(new StyleIbuGuideQuery(intent, target, 35m));

        Assert.Equal(GuideAnswerStatus.Unsupported, answer.Status);
        Assert.False(answer.IsComparisonInference);
        Assert.Empty(answer.Sources);
        Assert.Empty(answer.Citations);
        Assert.DoesNotContain(expectedUrl3B, answer.Text);
        Assert.DoesNotContain(expectedUrl5D, answer.Text);
    }

    [Fact]
    public void ModelGeneralAttribution_Create_ProducesRussianLabelWithoutLinkDocumentOrChunk()
    {
        var result = ModelGeneralAttribution.Create(
            0,
            "water-alkalinity-concept",
            "Общее определение щёлочности воды"
        );

        Assert.Equal("Общие знания модели", result.DisplayLabel);
        Assert.Equal(0, result.Source.Position);
        Assert.Equal(AnswerSourceKind.ModelGeneral, result.Source.Kind);
        Assert.Null(result.Source.DocumentVersionId);
        Assert.Null(result.Source.ChunkId);
        Assert.Equal("water-alkalinity-concept", result.Source.Locator);
        Assert.Equal("Общее определение щёлочности воды", result.Source.ClaimLabel);
    }

    [Fact]
    public void ModelGeneralAttribution_Create_RejectsNegativePositionAndBlankFields()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ModelGeneralAttribution.Create(-1, "loc", "claim")
        );
        Assert.Throws<ArgumentException>(() => ModelGeneralAttribution.Create(0, "   ", "claim"));
        Assert.Throws<ArgumentException>(() => ModelGeneralAttribution.Create(0, "loc", "   "));
    }

    [Fact]
    public void RenderSavedSources_SortsByPositionAndResolvesVerifiedGuideLinksWithoutReSearch()
    {
        var service = CreateVerifiedService();
        var request = new SavedAnswerSourcesRequest(
            PilsGuideAttributionTests.ownerUserId,
            PilsGuideAttributionTests.messageId
        );
        var snapshot = new SavedAnswerSourcesSnapshot(
            PilsGuideAttributionTests.ownerUserId,
            PilsGuideAttributionTests.messageId,
            new[]
            {
                new SavedAnswerSourceItem(
                    1,
                    AnswerSourceKind.Markdown,
                    PilsGuideAttributionTests.sampleVersionId,
                    null,
                    PilsGuideAttributionService.LocatorPils5D,
                    "Ориентир IBU для German Pils (5D)"
                ),
                new SavedAnswerSourceItem(
                    0,
                    AnswerSourceKind.Markdown,
                    PilsGuideAttributionTests.sampleVersionId,
                    null,
                    PilsGuideAttributionService.LocatorPils3B,
                    "Ориентир IBU для Czech Premium Pale Lager (3B)"
                ),
            }
        );

        var result = service.RenderSavedSources(request, snapshot);

        Assert.Equal(SavedSourcesRenderStatus.Rendered, result.Status);
        Assert.Equal(2, result.Items.Count);
        Assert.Equal(0, result.Items[0].Position);
        Assert.Equal(RenderedSourceResolution.VerifiedGuideSection, result.Items[0].Resolution);
        Assert.Equal(expectedUrl3B, result.Items[0].OfficialUrl);

        Assert.Equal(1, result.Items[1].Position);
        Assert.Equal(RenderedSourceResolution.VerifiedGuideSection, result.Items[1].Resolution);
        Assert.Equal(expectedUrl5D, result.Items[1].OfficialUrl);
    }

    [Fact]
    public void RenderSavedSources_ModelGeneralOnlySnapshot_RendersRussianLabelWithoutUrl()
    {
        var service = CreateVerifiedService();
        var request = new SavedAnswerSourcesRequest(
            PilsGuideAttributionTests.ownerUserId,
            PilsGuideAttributionTests.messageId
        );
        var snapshot = new SavedAnswerSourcesSnapshot(
            PilsGuideAttributionTests.ownerUserId,
            PilsGuideAttributionTests.messageId,
            new[]
            {
                new SavedAnswerSourceItem(
                    0,
                    AnswerSourceKind.ModelGeneral,
                    null,
                    null,
                    "general-brewing-concept",
                    "Общее пояснение понятия щёлочности"
                ),
            }
        );

        var result = service.RenderSavedSources(request, snapshot);

        Assert.Equal(SavedSourcesRenderStatus.Rendered, result.Status);
        var item = Assert.Single(result.Items);
        Assert.Equal(RenderedSourceResolution.ModelGeneral, item.Resolution);
        Assert.Equal(ModelGeneralAttribution.DisplayLabel, item.DisplayLabel);
        Assert.Null(item.DocumentVersionId);
        Assert.Null(item.OfficialUrl);
        Assert.Contains(ModelGeneralAttribution.DisplayLabel, result.Text);
        Assert.DoesNotContain("http", result.Text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RenderSavedSources_CrossOwnerRequest_DeniesAccessWithoutLeakingMetadata()
    {
        var service = CreateVerifiedService();
        var request = new SavedAnswerSourcesRequest(
            PilsGuideAttributionTests.otherUserId,
            PilsGuideAttributionTests.messageId
        );
        var snapshot = new SavedAnswerSourcesSnapshot(
            PilsGuideAttributionTests.ownerUserId,
            PilsGuideAttributionTests.messageId,
            new[]
            {
                new SavedAnswerSourceItem(
                    0,
                    AnswerSourceKind.Markdown,
                    PilsGuideAttributionTests.sampleVersionId,
                    null,
                    PilsGuideAttributionService.LocatorPils3B,
                    "Секретная метка владельца"
                ),
            }
        );

        var result = service.RenderSavedSources(request, snapshot);

        Assert.Equal(SavedSourcesRenderStatus.AccessDenied, result.Status);
        Assert.Empty(result.Items);
        Assert.DoesNotContain("pils-3b", result.Text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Секретная метка", result.Text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(
            PilsGuideAttributionTests.sampleVersionId.ToString(),
            result.Text,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.DoesNotContain(expectedUrl3B, result.Text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RenderSavedSources_EmptyIdsOrMessageMismatch_RejectsBeforeDisclosure()
    {
        var service = CreateVerifiedService();
        var validSnapshot = new SavedAnswerSourcesSnapshot(
            PilsGuideAttributionTests.ownerUserId,
            PilsGuideAttributionTests.messageId,
            new[]
            {
                new SavedAnswerSourceItem(
                    0,
                    AnswerSourceKind.Markdown,
                    PilsGuideAttributionTests.sampleVersionId,
                    null,
                    PilsGuideAttributionService.LocatorPils3B,
                    "Метка"
                ),
            }
        );

        var emptyUserResult = service.RenderSavedSources(
            new SavedAnswerSourcesRequest(Guid.Empty, PilsGuideAttributionTests.messageId),
            validSnapshot
        );
        Assert.Equal(SavedSourcesRenderStatus.InvalidRequest, emptyUserResult.Status);
        Assert.Empty(emptyUserResult.Items);

        var emptyMessageResult = service.RenderSavedSources(
            new SavedAnswerSourcesRequest(PilsGuideAttributionTests.ownerUserId, Guid.Empty),
            validSnapshot
        );
        Assert.Equal(SavedSourcesRenderStatus.InvalidRequest, emptyMessageResult.Status);
        Assert.Empty(emptyMessageResult.Items);

        var mismatchResult = service.RenderSavedSources(
            new SavedAnswerSourcesRequest(
                PilsGuideAttributionTests.ownerUserId,
                PilsGuideAttributionTests.otherMessageId
            ),
            validSnapshot
        );
        Assert.Equal(SavedSourcesRenderStatus.MessageMismatch, mismatchResult.Status);
        Assert.Empty(mismatchResult.Items);
    }

    [Fact]
    public void RenderSavedSources_UnavailableVersionOrUnknownSection_NeverSubstitutesLinks()
    {
        var service = CreateVerifiedService();
        var request = new SavedAnswerSourcesRequest(
            PilsGuideAttributionTests.ownerUserId,
            PilsGuideAttributionTests.messageId
        );
        var snapshot = new SavedAnswerSourcesSnapshot(
            PilsGuideAttributionTests.ownerUserId,
            PilsGuideAttributionTests.messageId,
            new[]
            {
                new SavedAnswerSourceItem(
                    0,
                    AnswerSourceKind.Markdown,
                    PilsGuideAttributionTests.otherVersionId,
                    null,
                    PilsGuideAttributionService.LocatorPils3B,
                    "Ссылка на прошлую редакцию"
                ),
                new SavedAnswerSourceItem(
                    1,
                    AnswerSourceKind.Markdown,
                    PilsGuideAttributionTests.sampleVersionId,
                    null,
                    "pils-unknown",
                    "Ссылка на неизвестный раздел"
                ),
            }
        );

        var result = service.RenderSavedSources(request, snapshot);

        Assert.Equal(SavedSourcesRenderStatus.Rendered, result.Status);
        Assert.Equal(2, result.Items.Count);

        Assert.Equal(
            RenderedSourceResolution.UnavailableDocumentVersion,
            result.Items[0].Resolution
        );
        Assert.Null(result.Items[0].OfficialUrl);

        Assert.Equal(RenderedSourceResolution.UnknownSectionLocator, result.Items[1].Resolution);
        Assert.Null(result.Items[1].OfficialUrl);

        Assert.DoesNotContain(expectedUrl3B, result.Text);
        Assert.DoesNotContain(expectedUrl5D, result.Text);
    }

    [Fact]
    public void RenderSavedSources_RejectsMalformedPositionsDuplicatesUnsupportedKindsAndInconsistentFields()
    {
        var service = CreateVerifiedService();
        var request = new SavedAnswerSourcesRequest(
            PilsGuideAttributionTests.ownerUserId,
            PilsGuideAttributionTests.messageId
        );

        var negativePosition = new SavedAnswerSourcesSnapshot(
            PilsGuideAttributionTests.ownerUserId,
            PilsGuideAttributionTests.messageId,
            new[]
            {
                new SavedAnswerSourceItem(
                    -1,
                    AnswerSourceKind.ModelGeneral,
                    null,
                    null,
                    "loc",
                    "claim"
                ),
            }
        );
        Assert.Equal(
            SavedSourcesRenderStatus.InvalidSnapshot,
            service.RenderSavedSources(request, negativePosition).Status
        );

        var duplicatePosition = new SavedAnswerSourcesSnapshot(
            PilsGuideAttributionTests.ownerUserId,
            PilsGuideAttributionTests.messageId,
            new[]
            {
                new SavedAnswerSourceItem(
                    0,
                    AnswerSourceKind.ModelGeneral,
                    null,
                    null,
                    "loc-1",
                    "claim-1"
                ),
                new SavedAnswerSourceItem(
                    0,
                    AnswerSourceKind.ModelGeneral,
                    null,
                    null,
                    "loc-2",
                    "claim-2"
                ),
            }
        );
        Assert.Equal(
            SavedSourcesRenderStatus.InvalidSnapshot,
            service.RenderSavedSources(request, duplicatePosition).Status
        );

        var ragKind = new SavedAnswerSourcesSnapshot(
            PilsGuideAttributionTests.ownerUserId,
            PilsGuideAttributionTests.messageId,
            new[]
            {
                new SavedAnswerSourceItem(
                    0,
                    AnswerSourceKind.Rag,
                    PilsGuideAttributionTests.sampleVersionId,
                    Guid.NewGuid(),
                    "chunk-1",
                    "claim"
                ),
            }
        );
        Assert.Equal(
            SavedSourcesRenderStatus.InvalidSnapshot,
            service.RenderSavedSources(request, ragKind).Status
        );

        var markdownWithChunk = new SavedAnswerSourcesSnapshot(
            PilsGuideAttributionTests.ownerUserId,
            PilsGuideAttributionTests.messageId,
            new[]
            {
                new SavedAnswerSourceItem(
                    0,
                    AnswerSourceKind.Markdown,
                    PilsGuideAttributionTests.sampleVersionId,
                    Guid.NewGuid(),
                    PilsGuideAttributionService.LocatorPils3B,
                    "claim"
                ),
            }
        );
        Assert.Equal(
            SavedSourcesRenderStatus.InvalidSnapshot,
            service.RenderSavedSources(request, markdownWithChunk).Status
        );

        var markdownWithoutVersion = new SavedAnswerSourcesSnapshot(
            PilsGuideAttributionTests.ownerUserId,
            PilsGuideAttributionTests.messageId,
            new[]
            {
                new SavedAnswerSourceItem(
                    0,
                    AnswerSourceKind.Markdown,
                    null,
                    null,
                    PilsGuideAttributionService.LocatorPils3B,
                    "claim"
                ),
            }
        );
        Assert.Equal(
            SavedSourcesRenderStatus.InvalidSnapshot,
            service.RenderSavedSources(request, markdownWithoutVersion).Status
        );

        var modelGeneralWithVersion = new SavedAnswerSourcesSnapshot(
            PilsGuideAttributionTests.ownerUserId,
            PilsGuideAttributionTests.messageId,
            new[]
            {
                new SavedAnswerSourceItem(
                    0,
                    AnswerSourceKind.ModelGeneral,
                    PilsGuideAttributionTests.sampleVersionId,
                    null,
                    "loc",
                    "claim"
                ),
            }
        );
        Assert.Equal(
            SavedSourcesRenderStatus.InvalidSnapshot,
            service.RenderSavedSources(request, modelGeneralWithVersion).Status
        );

        var blankClaimLabel = new SavedAnswerSourcesSnapshot(
            PilsGuideAttributionTests.ownerUserId,
            PilsGuideAttributionTests.messageId,
            new[]
            {
                new SavedAnswerSourceItem(
                    0,
                    AnswerSourceKind.ModelGeneral,
                    null,
                    null,
                    "loc",
                    "   "
                ),
            }
        );
        Assert.Equal(
            SavedSourcesRenderStatus.InvalidSnapshot,
            service.RenderSavedSources(request, blankClaimLabel).Status
        );
    }

    [Fact]
    public void RenderSavedSources_EmptySnapshot_ReturnsEmptyStatus()
    {
        var service = CreateVerifiedService();
        var request = new SavedAnswerSourcesRequest(
            PilsGuideAttributionTests.ownerUserId,
            PilsGuideAttributionTests.messageId
        );
        var snapshot = new SavedAnswerSourcesSnapshot(
            PilsGuideAttributionTests.ownerUserId,
            PilsGuideAttributionTests.messageId,
            Array.Empty<SavedAnswerSourceItem>()
        );

        var result = service.RenderSavedSources(request, snapshot);

        Assert.Equal(SavedSourcesRenderStatus.Empty, result.Status);
        Assert.Empty(result.Items);
    }

    [Fact]
    public void AnswerStyleIbuQuery_HighPrecisionDecimalBoundaries_FormatsExactlyWithoutSpuriousRoundingAndKeepsExactVerdicts()
    {
        var service = CreateVerifiedService();

        var answer5DHigh = service.AnswerStyleIbuQuery(
            new StyleIbuGuideQuery(
                GuideQueryIntent.GeneralStyleIbu,
                PilsStyleTarget.GermanPils5D,
                40.0000001m
            )
        );
        Assert.Equal(GuideAnswerStatus.Supported, answer5DHigh.Status);
        Assert.Contains("40.0000001 IBU", answer5DHigh.Text);
        Assert.DoesNotContain("40 IBU не попадает", answer5DHigh.Text);
        Assert.Contains("не попадает", answer5DHigh.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("выше диапазона", answer5DHigh.Text, StringComparison.OrdinalIgnoreCase);

        var answer3BLow = service.AnswerStyleIbuQuery(
            new StyleIbuGuideQuery(
                GuideQueryIntent.GeneralStyleIbu,
                PilsStyleTarget.CzechPremiumPaleLager3B,
                29.9999999m
            )
        );
        Assert.Equal(GuideAnswerStatus.Supported, answer3BLow.Status);
        Assert.Contains("29.9999999 IBU", answer3BLow.Text);
        Assert.DoesNotContain("30 IBU не попадает", answer3BLow.Text);
        Assert.Contains("не попадает", answer3BLow.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ниже диапазона", answer3BLow.Text, StringComparison.OrdinalIgnoreCase);

        var compareHigh = service.AnswerStyleIbuQuery(
            new StyleIbuGuideQuery(
                GuideQueryIntent.GeneralStyleIbu,
                PilsStyleTarget.Compare3BAnd5D,
                40.0000001m
            )
        );
        Assert.Equal(GuideAnswerStatus.Supported, compareHigh.Status);
        Assert.Contains("40.0000001 IBU", compareHigh.Text);
        Assert.Contains("попадает в ориентир 3B", compareHigh.Text);
        Assert.Contains("не попадает в ориентир 5D", compareHigh.Text);

        var compareLow = service.AnswerStyleIbuQuery(
            new StyleIbuGuideQuery(
                GuideQueryIntent.GeneralStyleIbu,
                PilsStyleTarget.Compare3BAnd5D,
                29.9999999m
            )
        );
        Assert.Equal(GuideAnswerStatus.Supported, compareLow.Status);
        Assert.Contains("29.9999999 IBU", compareLow.Text);
        Assert.Contains("попадает в ориентир 5D", compareLow.Text);
        Assert.Contains("не попадает в ориентир 3B", compareLow.Text);
    }

    [Fact]
    public void RenderSavedSources_InjectedUrlAndNewlineInClaimLabels_NeverEmitsUntrustedTextAndRetainsMetadata()
    {
        var service = CreateVerifiedService();
        var request = new SavedAnswerSourcesRequest(
            PilsGuideAttributionTests.ownerUserId,
            PilsGuideAttributionTests.messageId
        );
        const string markdownClaim =
            "Проверь https://evil.example/md\n2. Поддельная строка — https://evil.example/forged";
        const string modelClaim = "Смотри https://evil.example/model\n3. Ещё подделка";

        var snapshot = new SavedAnswerSourcesSnapshot(
            PilsGuideAttributionTests.ownerUserId,
            PilsGuideAttributionTests.messageId,
            new[]
            {
                new SavedAnswerSourceItem(
                    0,
                    AnswerSourceKind.Markdown,
                    PilsGuideAttributionTests.sampleVersionId,
                    null,
                    PilsGuideAttributionService.LocatorPils3B,
                    markdownClaim
                ),
                new SavedAnswerSourceItem(
                    1,
                    AnswerSourceKind.ModelGeneral,
                    null,
                    null,
                    "general-concept",
                    modelClaim
                ),
            }
        );

        var result = service.RenderSavedSources(request, snapshot);

        Assert.Equal(SavedSourcesRenderStatus.Rendered, result.Status);
        Assert.Equal(2, result.Items.Count);
        Assert.DoesNotContain("evil.example", result.Text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Поддельная строка", result.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Ещё подделка", result.Text, StringComparison.Ordinal);
        Assert.Contains(expectedUrl3B, result.Text);
        Assert.Contains(ModelGeneralAttribution.DisplayLabel, result.Text);
        Assert.Equal(3, result.Text.Split('\n').Length);
        Assert.Equal(markdownClaim, result.Items[0].ClaimLabel);
        Assert.Equal(modelClaim, result.Items[1].ClaimLabel);
    }

    [Fact]
    public void RenderSavedSources_ModelGeneralOnlyWithInjectedUrlInClaimLabel_EmitsNoUrls()
    {
        var service = CreateVerifiedService();
        var request = new SavedAnswerSourcesRequest(
            PilsGuideAttributionTests.ownerUserId,
            PilsGuideAttributionTests.messageId
        );
        const string injectedClaim =
            "Общее пояснение https://evil.example/phish\n2. https://evil.example/second";

        var snapshot = new SavedAnswerSourcesSnapshot(
            PilsGuideAttributionTests.ownerUserId,
            PilsGuideAttributionTests.messageId,
            new[]
            {
                new SavedAnswerSourceItem(
                    0,
                    AnswerSourceKind.ModelGeneral,
                    null,
                    null,
                    "general-concept",
                    injectedClaim
                ),
            }
        );

        var result = service.RenderSavedSources(request, snapshot);

        Assert.Equal(SavedSourcesRenderStatus.Rendered, result.Status);
        var item = Assert.Single(result.Items);
        Assert.Equal(RenderedSourceResolution.ModelGeneral, item.Resolution);
        Assert.Null(item.OfficialUrl);
        Assert.Equal(injectedClaim, item.ClaimLabel);
        Assert.Contains(ModelGeneralAttribution.DisplayLabel, result.Text);
        Assert.DoesNotContain("http", result.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, result.Text.Split('\n').Length);
    }

    [Fact]
    public void RenderSavedSources_PaddedKnownSectionLocator_DoesNotSilentlyTrimToVerified()
    {
        var service = CreateVerifiedService();
        var request = new SavedAnswerSourcesRequest(
            PilsGuideAttributionTests.ownerUserId,
            PilsGuideAttributionTests.messageId
        );
        var snapshot = new SavedAnswerSourcesSnapshot(
            PilsGuideAttributionTests.ownerUserId,
            PilsGuideAttributionTests.messageId,
            new[]
            {
                new SavedAnswerSourceItem(
                    0,
                    AnswerSourceKind.Markdown,
                    PilsGuideAttributionTests.sampleVersionId,
                    null,
                    " pils-3b ",
                    "Секция с пробелами"
                ),
                new SavedAnswerSourceItem(
                    1,
                    AnswerSourceKind.Markdown,
                    PilsGuideAttributionTests.sampleVersionId,
                    null,
                    "pils-5d\t",
                    "Секция с табуляцией"
                ),
            }
        );

        var result = service.RenderSavedSources(request, snapshot);

        Assert.Equal(SavedSourcesRenderStatus.Rendered, result.Status);
        Assert.Equal(2, result.Items.Count);
        Assert.Equal(RenderedSourceResolution.UnknownSectionLocator, result.Items[0].Resolution);
        Assert.Null(result.Items[0].OfficialUrl);
        Assert.Equal(RenderedSourceResolution.UnknownSectionLocator, result.Items[1].Resolution);
        Assert.Null(result.Items[1].OfficialUrl);
        Assert.DoesNotContain(expectedUrl3B, result.Text);
        Assert.DoesNotContain(expectedUrl5D, result.Text);
    }

    [Fact]
    public void RenderSavedSources_MaxIntPosition_DoesNotOverflowDisplayIndex()
    {
        var service = CreateVerifiedService();
        var request = new SavedAnswerSourcesRequest(
            PilsGuideAttributionTests.ownerUserId,
            PilsGuideAttributionTests.messageId
        );
        var snapshot = new SavedAnswerSourcesSnapshot(
            PilsGuideAttributionTests.ownerUserId,
            PilsGuideAttributionTests.messageId,
            new[]
            {
                new SavedAnswerSourceItem(
                    int.MaxValue,
                    AnswerSourceKind.Markdown,
                    PilsGuideAttributionTests.sampleVersionId,
                    null,
                    PilsGuideAttributionService.LocatorPils5D,
                    "Ориентир IBU для German Pils (5D)"
                ),
            }
        );

        var result = service.RenderSavedSources(request, snapshot);

        Assert.Equal(SavedSourcesRenderStatus.Rendered, result.Status);
        var item = Assert.Single(result.Items);
        Assert.Equal(int.MaxValue, item.Position);
        Assert.Contains("2147483648.", result.Text);
        Assert.DoesNotContain("-2147483648", result.Text);
    }

    private static PilsGuideAttributionService CreateVerifiedService()
    {
        var bytes = ReadActualPilsGuideBytes();
        return PilsGuideAttributionService.Create(
            PilsGuideAttributionTests.sampleVersionId,
            PilsGuideAttributionService.ExpectedRelativePath,
            PilsGuideAttributionService.ExpectedGitRevision,
            bytes
        );
    }

    private static byte[] ReadActualPilsGuideBytes()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "docs", "knowledge", "pils.md");
            if (File.Exists(candidate))
            {
                return File.ReadAllBytes(candidate);
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException(
            "Could not locate docs/knowledge/pils.md from test base directory."
        );
    }
}

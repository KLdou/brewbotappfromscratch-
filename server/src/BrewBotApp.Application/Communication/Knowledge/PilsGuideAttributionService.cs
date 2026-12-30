using System.Collections.ObjectModel;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace BrewBotApp.Application.Communication.Knowledge;

public sealed class PilsGuideAttributionService : IPilsGuideAttributionService
{
    public const string ExpectedRelativePath = "docs/knowledge/pils.md";
    public const string ExpectedGitRevision = "f2fc1d85e996db660941b24210a46a11f6cd9661";
    public const string ExpectedContentSha256 =
        "ca0ba99b7a89b6c011923cb06fd3d9f8276d4eddbaf9145572a5e9a83d23aae6";
    public const string LocatorPils3B = "pils-3b";
    public const string LocatorPils5D = "pils-5d";

    private static readonly Regex headingRegex = new(
        @"^##\s+(?<locator>[a-z0-9-]+)\s+—\s+(?<title>.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant
    );
    private static readonly Regex ibuRangeRegex = new(
        @"(?<min>\d+)–(?<max>\d+)\s+IBU",
        RegexOptions.Compiled | RegexOptions.CultureInvariant
    );
    private static readonly Regex markdownLinkRegex = new(
        @"\[(?<label>[^\]]+)\]\((?<url>https://[^)\s]+)\)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant
    );

    private readonly Guid documentVersionId;
    private readonly string relativePath;
    private readonly string gitRevision;
    private readonly string contentSha256;
    private readonly VerifiedGuideSection section3B;
    private readonly VerifiedGuideSection section5D;
    private readonly ReadOnlyDictionary<string, VerifiedGuideSection> sectionsByLocator;

    private PilsGuideAttributionService(
        Guid documentVersionId,
        string relativePath,
        string gitRevision,
        string contentSha256,
        VerifiedGuideSection section3B,
        VerifiedGuideSection section5D
    )
    {
        this.documentVersionId = documentVersionId;
        this.relativePath = relativePath;
        this.gitRevision = gitRevision;
        this.contentSha256 = contentSha256;
        this.section3B = section3B;
        this.section5D = section5D;
        this.sectionsByLocator = new ReadOnlyDictionary<string, VerifiedGuideSection>(
            new Dictionary<string, VerifiedGuideSection>(StringComparer.Ordinal)
            {
                [section3B.Locator] = section3B,
                [section5D.Locator] = section5D,
            }
        );
    }

    public Guid DocumentVersionId => this.documentVersionId;
    public string RelativePath => this.relativePath;
    public string GitRevision => this.gitRevision;
    public string ContentSha256 => this.contentSha256;

    public static PilsGuideAttributionService Create(
        Guid documentVersionId,
        string relativePath,
        string gitRevision,
        ReadOnlySpan<byte> markdownBytes
    )
    {
        if (documentVersionId == Guid.Empty)
        {
            throw new ArgumentException(
                "Document version ID must be non-empty.",
                nameof(documentVersionId)
            );
        }

        if (
            !string.Equals(
                relativePath,
                PilsGuideAttributionService.ExpectedRelativePath,
                StringComparison.Ordinal
            )
        )
        {
            throw new ArgumentException(
                "Relative path does not match the pinned Pils guide path.",
                nameof(relativePath)
            );
        }

        if (
            !string.Equals(
                gitRevision,
                PilsGuideAttributionService.ExpectedGitRevision,
                StringComparison.Ordinal
            )
        )
        {
            throw new ArgumentException(
                "Git revision does not match the pinned Pils guide revision.",
                nameof(gitRevision)
            );
        }

        if (markdownBytes.IsEmpty)
        {
            throw new ArgumentException(
                "Markdown content bytes must not be empty.",
                nameof(markdownBytes)
            );
        }

        var snapshot = markdownBytes.ToArray();
        var actualHash = ComputeSha256Hex(snapshot);
        if (
            !string.Equals(
                actualHash,
                PilsGuideAttributionService.ExpectedContentSha256,
                StringComparison.Ordinal
            )
        )
        {
            throw new ArgumentException(
                "Markdown content SHA-256 does not match the pinned Pils guide hash.",
                nameof(markdownBytes)
            );
        }

        var markdownText = Encoding.UTF8.GetString(snapshot);
        var parsedSections = ParseVerifiedSections(markdownText);
        if (
            !parsedSections.TryGetValue(PilsGuideAttributionService.LocatorPils3B, out var parsed3B)
            || !parsedSections.TryGetValue(
                PilsGuideAttributionService.LocatorPils5D,
                out var parsed5D
            )
        )
        {
            throw new InvalidOperationException(
                "Verified Pils guide is missing required pils-3b or pils-5d sections."
            );
        }

        return new PilsGuideAttributionService(
            documentVersionId,
            relativePath,
            gitRevision,
            actualHash,
            parsed3B,
            parsed5D
        );
    }

    public GuideStyleIbuAnswer AnswerStyleIbuQuery(StyleIbuGuideQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.Ibu.HasValue && query.Ibu.Value < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(query), "IBU value must be non-negative.");
        }

        if (query.Intent != GuideQueryIntent.GeneralStyleIbu)
        {
            return CreateUnsupportedAnswer(query.Intent);
        }

        return query.Target switch
        {
            PilsStyleTarget.CzechPremiumPaleLager3B => this.AnswerSingleSection(
                this.section3B,
                query.Ibu
            ),
            PilsStyleTarget.GermanPils5D => this.AnswerSingleSection(this.section5D, query.Ibu),
            PilsStyleTarget.Compare3BAnd5D => this.AnswerComparison(query.Ibu),
            _ => CreateUnsupportedAnswer(query.Intent),
        };
    }

    public SavedSourcesRenderResult RenderSavedSources(
        SavedAnswerSourcesRequest request,
        SavedAnswerSourcesSnapshot snapshot
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(snapshot);

        if (
            request.RequestingUserId == Guid.Empty
            || request.RequestedMessageId == Guid.Empty
            || snapshot.OwnerUserId == Guid.Empty
            || snapshot.MessageId == Guid.Empty
        )
        {
            return new SavedSourcesRenderResult(
                SavedSourcesRenderStatus.InvalidRequest,
                "Запрос источников некорректен: требуются непустые идентификаторы владельца и сообщения.",
                Array.Empty<RenderedAnswerSourceItem>()
            );
        }

        if (snapshot.OwnerUserId != request.RequestingUserId)
        {
            return new SavedSourcesRenderResult(
                SavedSourcesRenderStatus.AccessDenied,
                "Доступ к источникам сообщения запрещён.",
                Array.Empty<RenderedAnswerSourceItem>()
            );
        }

        if (snapshot.MessageId != request.RequestedMessageId)
        {
            return new SavedSourcesRenderResult(
                SavedSourcesRenderStatus.MessageMismatch,
                "Сохранённый снимок источников не относится к запрошенному сообщению.",
                Array.Empty<RenderedAnswerSourceItem>()
            );
        }

        if (snapshot.Sources is null)
        {
            return CreateInvalidSnapshotResult();
        }

        if (snapshot.Sources.Count == 0)
        {
            return new SavedSourcesRenderResult(
                SavedSourcesRenderStatus.Empty,
                "Для этого сообщения не сохранено источников.",
                Array.Empty<RenderedAnswerSourceItem>()
            );
        }

        var validatedItems = new List<SavedAnswerSourceItem>(snapshot.Sources.Count);
        var seenPositions = new HashSet<int>();

        foreach (var item in snapshot.Sources)
        {
            if (!IsValidSavedSourceItem(item, seenPositions))
            {
                return CreateInvalidSnapshotResult();
            }

            validatedItems.Add(item);
        }

        validatedItems.Sort((left, right) => left.Position.CompareTo(right.Position));

        var renderedItems = new List<RenderedAnswerSourceItem>(validatedItems.Count);
        var textBuilder = new StringBuilder();
        textBuilder.Append("Источники ответа:");

        foreach (var item in validatedItems)
        {
            var rendered = this.ResolveSavedSourceItem(item);
            renderedItems.Add(rendered);

            var displayIndex = (long)rendered.Position + 1L;
            textBuilder.Append('\n');
            textBuilder.Append(displayIndex.ToString(CultureInfo.InvariantCulture));
            textBuilder.Append(". ");
            textBuilder.Append(rendered.DisplayLabel);

            if (rendered.OfficialUrl is not null)
            {
                textBuilder.Append(" (");
                textBuilder.Append(rendered.OfficialUrl);
                textBuilder.Append(')');
            }
        }

        return new SavedSourcesRenderResult(
            SavedSourcesRenderStatus.Rendered,
            textBuilder.ToString(),
            renderedItems.AsReadOnly()
        );
    }

    private GuideStyleIbuAnswer AnswerSingleSection(VerifiedGuideSection section, decimal? ibu)
    {
        var claimLabel = $"Ориентир IBU и характер {section.Title}";
        var rangeText = $"{FormatNumber(section.MinIbu)}–{FormatNumber(section.MaxIbu)} IBU";
        string prose;

        if (ibu.HasValue)
        {
            var ibuText = FormatNumber(ibu.Value);
            var isInRange = ibu.Value >= section.MinIbu && ibu.Value <= section.MaxIbu;
            var verdict =
                isInRange
                    ? $"{ibuText} IBU попадает в ориентир {section.OfficialLabel} ({rangeText})."
                : ibu.Value < section.MinIbu
                    ? $"{ibuText} IBU не попадает в ориентир {section.OfficialLabel} ({rangeText}): значение ниже диапазона."
                : $"{ibuText} IBU не попадает в ориентир {section.OfficialLabel} ({rangeText}): значение выше диапазона.";

            prose =
                $"{verdict} {section.CharacterSummary} Источник: {section.OfficialLabel} ({section.OfficialUrl}).";
        }
        else
        {
            prose =
                $"{section.BodyText} Источник: {section.OfficialLabel} ({section.OfficialUrl}).";
        }

        var source = new AnswerSourceRecord(
            Position: 0,
            Kind: AnswerSourceKind.Markdown,
            DocumentVersionId: this.documentVersionId,
            ChunkId: null,
            Locator: section.Locator,
            ClaimLabel: claimLabel
        );

        var citation = new VerifiedSourceCitation(
            Position: 0,
            DocumentVersionId: this.documentVersionId,
            Locator: section.Locator,
            ClaimLabel: claimLabel,
            OfficialLabel: section.OfficialLabel,
            OfficialUrl: section.OfficialUrl
        );

        return new GuideStyleIbuAnswer(
            GuideAnswerStatus.Supported,
            prose,
            IsComparisonInference: false,
            Sources: new ReadOnlyCollection<AnswerSourceRecord>(new[] { source }),
            Citations: new ReadOnlyCollection<VerifiedSourceCitation>(new[] { citation })
        );
    }

    private GuideStyleIbuAnswer AnswerComparison(decimal? ibu)
    {
        var range3B =
            $"{FormatNumber(this.section3B.MinIbu)}–{FormatNumber(this.section3B.MaxIbu)} IBU";
        var range5D =
            $"{FormatNumber(this.section5D.MinIbu)}–{FormatNumber(this.section5D.MaxIbu)} IBU";

        string comparisonLead;
        if (ibu.HasValue)
        {
            var ibuText = FormatNumber(ibu.Value);
            var in3B = ibu.Value >= this.section3B.MinIbu && ibu.Value <= this.section3B.MaxIbu;
            var in5D = ibu.Value >= this.section5D.MinIbu && ibu.Value <= this.section5D.MaxIbu;

            if (in3B && in5D)
            {
                comparisonLead =
                    $"Вывод (сравнение): {ibuText} IBU попадает в оба диапазона — 3B ({range3B}) и 5D ({range5D}).";
            }
            else if (in5D)
            {
                comparisonLead =
                    $"Вывод (сравнение): {ibuText} IBU попадает в ориентир 5D ({range5D}), но не попадает в ориентир 3B ({range3B}).";
            }
            else if (in3B)
            {
                comparisonLead =
                    $"Вывод (сравнение): {ibuText} IBU попадает в ориентир 3B ({range3B}), но не попадает в ориентир 5D ({range5D}).";
            }
            else
            {
                comparisonLead =
                    $"Вывод (сравнение): {ibuText} IBU не попадает ни в ориентир 3B ({range3B}), ни в ориентир 5D ({range5D}).";
            }
        }
        else
        {
            comparisonLead =
                $"Вывод (сравнение): ориентир 3B — {range3B}, ориентир 5D — {range5D}.";
        }

        var prose =
            $"{comparisonLead} Одного значения IBU для выбора стиля недостаточно: у 3B горечь мягче, солод заметнее и тело обычно полнее, а 5D обычно легче и суше в финише. Это справочное сравнение, а не измерение варки и не расчёт рецепта. Источники: {this.section3B.OfficialLabel} ({this.section3B.OfficialUrl}); {this.section5D.OfficialLabel} ({this.section5D.OfficialUrl}).";

        var claim3B = $"Ориентир IBU и характер {this.section3B.Title}";
        var claim5D = $"Ориентир IBU и характер {this.section5D.Title}";

        var sources = new ReadOnlyCollection<AnswerSourceRecord>(
            new[]
            {
                new AnswerSourceRecord(
                    Position: 0,
                    Kind: AnswerSourceKind.Markdown,
                    DocumentVersionId: this.documentVersionId,
                    ChunkId: null,
                    Locator: this.section3B.Locator,
                    ClaimLabel: claim3B
                ),
                new AnswerSourceRecord(
                    Position: 1,
                    Kind: AnswerSourceKind.Markdown,
                    DocumentVersionId: this.documentVersionId,
                    ChunkId: null,
                    Locator: this.section5D.Locator,
                    ClaimLabel: claim5D
                ),
            }
        );

        var citations = new ReadOnlyCollection<VerifiedSourceCitation>(
            new[]
            {
                new VerifiedSourceCitation(
                    Position: 0,
                    DocumentVersionId: this.documentVersionId,
                    Locator: this.section3B.Locator,
                    ClaimLabel: claim3B,
                    OfficialLabel: this.section3B.OfficialLabel,
                    OfficialUrl: this.section3B.OfficialUrl
                ),
                new VerifiedSourceCitation(
                    Position: 1,
                    DocumentVersionId: this.documentVersionId,
                    Locator: this.section5D.Locator,
                    ClaimLabel: claim5D,
                    OfficialLabel: this.section5D.OfficialLabel,
                    OfficialUrl: this.section5D.OfficialUrl
                ),
            }
        );

        return new GuideStyleIbuAnswer(
            GuideAnswerStatus.Supported,
            prose,
            IsComparisonInference: true,
            Sources: sources,
            Citations: citations
        );
    }

    private RenderedAnswerSourceItem ResolveSavedSourceItem(SavedAnswerSourceItem item)
    {
        var locator = item.Locator!;
        var claimLabel = item.ClaimLabel!.Trim();

        if (item.Kind == AnswerSourceKind.ModelGeneral)
        {
            return new RenderedAnswerSourceItem(
                item.Position,
                item.Kind,
                RenderedSourceResolution.ModelGeneral,
                ModelGeneralAttribution.DisplayLabel,
                locator,
                claimLabel,
                DocumentVersionId: null,
                OfficialUrl: null
            );
        }

        if (item.DocumentVersionId != this.documentVersionId)
        {
            return new RenderedAnswerSourceItem(
                item.Position,
                item.Kind,
                RenderedSourceResolution.UnavailableDocumentVersion,
                "Недоступная редакция справочника",
                locator,
                claimLabel,
                item.DocumentVersionId,
                OfficialUrl: null
            );
        }

        if (this.sectionsByLocator.TryGetValue(locator, out var section))
        {
            return new RenderedAnswerSourceItem(
                item.Position,
                item.Kind,
                RenderedSourceResolution.VerifiedGuideSection,
                section.OfficialLabel,
                section.Locator,
                claimLabel,
                item.DocumentVersionId,
                section.OfficialUrl
            );
        }

        return new RenderedAnswerSourceItem(
            item.Position,
            item.Kind,
            RenderedSourceResolution.UnknownSectionLocator,
            "Неизвестный раздел справочника",
            locator,
            claimLabel,
            item.DocumentVersionId,
            OfficialUrl: null
        );
    }

    private static bool IsValidSavedSourceItem(
        SavedAnswerSourceItem? item,
        HashSet<int> seenPositions
    )
    {
        if (item is null || item.Position < 0 || !seenPositions.Add(item.Position))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(item.Locator) || string.IsNullOrWhiteSpace(item.ClaimLabel))
        {
            return false;
        }

        if (item.Kind == AnswerSourceKind.Markdown)
        {
            return item.DocumentVersionId.HasValue
                && item.DocumentVersionId.Value != Guid.Empty
                && !item.ChunkId.HasValue;
        }

        if (item.Kind == AnswerSourceKind.ModelGeneral)
        {
            return !item.DocumentVersionId.HasValue && !item.ChunkId.HasValue;
        }

        return false;
    }

    private static SavedSourcesRenderResult CreateInvalidSnapshotResult()
    {
        return new SavedSourcesRenderResult(
            SavedSourcesRenderStatus.InvalidSnapshot,
            "Сохранённый снимок источников повреждён или содержит неподдерживаемый формат.",
            Array.Empty<RenderedAnswerSourceItem>()
        );
    }

    private static GuideStyleIbuAnswer CreateUnsupportedAnswer(GuideQueryIntent intent)
    {
        var message = intent switch
        {
            GuideQueryIntent.PersonalBrewData =>
                "Справочник стилей не содержит личных данных ваших варок. Запросите данные конкретной варки отдельно.",
            GuideQueryIntent.RecipeCalculation =>
                "Справочник стилей не выполняет расчёт рецепта или IBU. Для расчётов используйте отдельный инструмент.",
            GuideQueryIntent.WaterChemistry =>
                "Справочник стилей не охватывает состав и химию воды. Данные о воде и прогнозы pH здесь не поддерживаются.",
            _ =>
                "Запрос не поддерживается: этот справочник отвечает только на общие вопросы по ориентирам IBU стилей BJCP 3B и 5D.",
        };

        return new GuideStyleIbuAnswer(
            GuideAnswerStatus.Unsupported,
            message,
            IsComparisonInference: false,
            Sources: Array.Empty<AnswerSourceRecord>(),
            Citations: Array.Empty<VerifiedSourceCitation>()
        );
    }

    private static string ComputeSha256Hex(ReadOnlySpan<byte> bytes)
    {
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string FormatNumber(decimal value)
    {
        return value.ToString("0.#############################", CultureInfo.InvariantCulture);
    }

    private static Dictionary<string, VerifiedGuideSection> ParseVerifiedSections(
        string markdownText
    )
    {
        var normalized = markdownText.Replace("\r\n", "\n", StringComparison.Ordinal);
        var lines = normalized.Split('\n');
        var sections = new Dictionary<string, VerifiedGuideSection>(StringComparer.Ordinal);

        string? currentLocator = null;
        string? currentTitle = null;
        var currentLines = new List<string>();

        foreach (var line in lines)
        {
            var headingMatch = PilsGuideAttributionService.headingRegex.Match(line);
            if (headingMatch.Success)
            {
                if (currentLocator is not null && currentTitle is not null)
                {
                    sections[currentLocator] = BuildVerifiedSection(
                        currentLocator,
                        currentTitle,
                        currentLines
                    );
                }

                currentLocator = headingMatch.Groups["locator"].Value;
                currentTitle = headingMatch.Groups["title"].Value.Trim();
                currentLines.Clear();
                continue;
            }

            if (currentLocator is not null)
            {
                currentLines.Add(line);
            }
        }

        if (currentLocator is not null && currentTitle is not null)
        {
            sections[currentLocator] = BuildVerifiedSection(
                currentLocator,
                currentTitle,
                currentLines
            );
        }

        return sections;
    }

    private static VerifiedGuideSection BuildVerifiedSection(
        string locator,
        string title,
        List<string> lines
    )
    {
        var bodyLines = new List<string>();
        var fullSectionText = string.Join('\n', lines);

        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("Основание:", StringComparison.Ordinal))
            {
                break;
            }

            if (!string.IsNullOrEmpty(trimmed))
            {
                bodyLines.Add(trimmed);
            }
        }

        var bodyText = string.Join(' ', bodyLines);
        var rangeMatch = PilsGuideAttributionService.ibuRangeRegex.Match(bodyText);
        var linkMatch = PilsGuideAttributionService.markdownLinkRegex.Match(fullSectionText);

        if (!rangeMatch.Success || !linkMatch.Success || string.IsNullOrWhiteSpace(bodyText))
        {
            throw new InvalidOperationException(
                $"Verified section '{locator}' does not contain expected IBU range and official link."
            );
        }

        var minIbu = decimal.Parse(rangeMatch.Groups["min"].Value, CultureInfo.InvariantCulture);
        var maxIbu = decimal.Parse(rangeMatch.Groups["max"].Value, CultureInfo.InvariantCulture);

        var firstPeriodIndex = bodyText.IndexOf('.');
        var characterSummary =
            firstPeriodIndex >= 0 && firstPeriodIndex + 1 < bodyText.Length
                ? bodyText[(firstPeriodIndex + 1)..].Trim()
                : bodyText;

        return new VerifiedGuideSection(
            locator,
            title,
            minIbu,
            maxIbu,
            linkMatch.Groups["label"].Value,
            linkMatch.Groups["url"].Value,
            bodyText,
            characterSummary
        );
    }

    private sealed record VerifiedGuideSection(
        string Locator,
        string Title,
        decimal MinIbu,
        decimal MaxIbu,
        string OfficialLabel,
        string OfficialUrl,
        string BodyText,
        string CharacterSummary
    );
}

using System.Globalization;
using System.Text;
using BrewBotApp.Application.Communication.BrewDay;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Formats verified read-only Telegram slash route outcomes as bounded plain-text Russian replies.
/// </summary>
internal static class TelegramSlashReplyFormatter
{
    public const int MaxMessageUtf16Length = 4096;

    private const string unsupportedSlashReply =
        "Неизвестная команда. Доступны команды: /status, /timers, /stock.";
    private const string unavailableReply = "Данные сейчас недоступны. Попробуйте позже.";
    private const string sessionSelectionRequiredReply = "Укажите, какую варку использовать.";
    private const string defaultName = "Без названия";
    private const string defaultUnit = "без ед.";
    private const string utcTimestampFormat = "yyyy-MM-dd HH:mm:ss 'UTC'";

    public static string? TryFormat(Guid expectedInboxId, BrewDaySlashRouteResult? result)
    {
        if (expectedInboxId == Guid.Empty || result is null)
        {
            return null;
        }

        if (result.CorrelationId != expectedInboxId)
        {
            return null;
        }

        return result.Outcome switch
        {
            BrewDaySlashRouteOutcome.UnsupportedSlashCommand => FormatUnsupportedSlash(result),
            BrewDaySlashRouteOutcome.BrewDayRead => FormatBrewDayReadRoute(expectedInboxId, result),
            BrewDaySlashRouteOutcome.InventoryTurn => FormatInventoryTurnRoute(
                expectedInboxId,
                result
            ),
            BrewDaySlashRouteOutcome.NotACommand => null,
            _ => null,
        };
    }

    private static string? FormatUnsupportedSlash(BrewDaySlashRouteResult result)
    {
        if (result.BrewDayReadResult is not null || result.InventoryTurnResult is not null)
        {
            return null;
        }

        return unsupportedSlashReply;
    }

    private static string? FormatBrewDayReadRoute(
        Guid expectedInboxId,
        BrewDaySlashRouteResult result
    )
    {
        var read = result.BrewDayReadResult;
        if (
            read is null
            || result.InventoryTurnResult is not null
            || read.CorrelationId != expectedInboxId
        )
        {
            return null;
        }

        return read.Outcome switch
        {
            BrewDayReadOutcome.SessionSelectionRequired => read.Status is null
            && read.Timers is null
            && read.QueryFailureKind is null
                ? sessionSelectionRequiredReply
                : null,
            BrewDayReadOutcome.Status => read.Status is not null
            && read.Timers is null
            && read.QueryFailureKind is null
            && IsValidStatus(read.Status)
                ? FormatStatus(read.Status)
                : null,
            BrewDayReadOutcome.Timers => read.Timers is not null
            && read.Status is null
            && read.QueryFailureKind is null
            && IsValidTimers(read.Timers)
                ? FormatTimers(read.Timers)
                : null,
            BrewDayReadOutcome.QueryFailed or BrewDayReadOutcome.InvalidQueryResponse => read.Status
                is null
            && read.Timers is null
                ? unavailableReply
                : null,
            _ => null,
        };
    }

    private static string? FormatInventoryTurnRoute(
        Guid expectedInboxId,
        BrewDaySlashRouteResult result
    )
    {
        var turn = result.InventoryTurnResult;
        if (
            turn is null
            || result.BrewDayReadResult is not null
            || turn.CorrelationId != expectedInboxId
        )
        {
            return null;
        }

        return turn.Outcome switch
        {
            InventoryTurnOutcome.StockDetailed => turn.DetailedPage is not null
            && turn.PackageHistoryPage is null
            && turn.CommittedReceipt is null
            && turn.CanonicalSearchPage is null
            && IsValidDetailedPage(turn.DetailedPage)
                ? FormatStock(turn.DetailedPage)
                : null,
            InventoryTurnOutcome.ApplicationFailed => unavailableReply,
            _ => null,
        };
    }

    private static bool IsValidStatus(BrewDayStatusView status)
    {
        if (
            status.BrewSessionId == Guid.Empty
            || status.CompletedStepCount < 0
            || status.TotalStepCount < 0
            || status.CompletedStepCount > status.TotalStepCount
            || status.CurrentSteps is null
            || status.NextSteps is null
        )
        {
            return false;
        }

        return AreValidSteps(status.CurrentSteps) && AreValidSteps(status.NextSteps);
    }

    private static bool AreValidSteps(IReadOnlyList<BrewDayStepStatus> steps)
    {
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            if (step is null || step.StepId == Guid.Empty)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidTimers(BrewDayTimersView timers)
    {
        if (
            timers.BrewSessionId == Guid.Empty
            || timers.Items is null
            || timers.TotalCount < 0
            || timers.Offset < 0
            || timers.Limit < 1
            || timers.Items.Count > timers.Limit
            || timers.TotalCount < timers.Items.Count
        )
        {
            return false;
        }

        if (timers.Items.Count > 0 && (long)timers.Offset + timers.Items.Count > timers.TotalCount)
        {
            return false;
        }

        if (timers.Items.Count == 0 && timers.Offset < timers.TotalCount)
        {
            return false;
        }

        var expectedIsEmpty = timers.TotalCount == 0 && timers.Items.Count == 0;
        var expectedHasMore = (long)timers.Offset + timers.Items.Count < timers.TotalCount;
        var expectedIsPartial =
            !expectedIsEmpty && (timers.Offset > 0 || timers.Items.Count < timers.TotalCount);

        if (
            timers.IsEmpty != expectedIsEmpty
            || timers.HasMore != expectedHasMore
            || timers.IsPartial != expectedIsPartial
        )
        {
            return false;
        }

        for (var i = 0; i < timers.Items.Count; i++)
        {
            if (timers.Items[i] is null)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidDetailedPage(InventoryDetailedPage page)
    {
        if (
            page.Items is null
            || page.Query is null
            || page.TotalRows < 0
            || page.Query.Offset < 0
            || page.Query.Limit < 1
            || page.Items.Count > page.Query.Limit
            || page.TotalRows < page.Items.Count
        )
        {
            return false;
        }

        if (page.Items.Count > 0 && (long)page.Query.Offset + page.Items.Count > page.TotalRows)
        {
            return false;
        }

        if (page.Items.Count == 0 && page.Query.Offset < page.TotalRows)
        {
            return false;
        }

        var expectedHasMore = (long)page.Query.Offset + page.Items.Count < page.TotalRows;
        if (page.HasMore != expectedHasMore)
        {
            return false;
        }

        for (var i = 0; i < page.Items.Count; i++)
        {
            var item = page.Items[i];
            if (item is null || item.PackageCount < 0)
            {
                return false;
            }
        }

        return true;
    }

    private static string FormatStatus(BrewDayStatusView status)
    {
        var builder = new StringBuilder();
        builder.Append("Статус варки: ");
        builder.Append(LocalizeSessionStage(status.Status));
        builder.Append("\nШаги: ");
        builder.Append(status.CompletedStepCount.ToString(CultureInfo.InvariantCulture));
        builder.Append('/');
        builder.Append(status.TotalStepCount.ToString(CultureInfo.InvariantCulture));

        if (status.CurrentSteps.Count == 0 && status.NextSteps.Count == 0)
        {
            builder.Append("\nТекущие шаги: нет\nСледующие шаги: нет");
            return builder.ToString();
        }

        var rows = new List<BoundedRow>(status.CurrentSteps.Count + status.NextSteps.Count);
        if (status.CurrentSteps.Count == 0)
        {
            builder.Append("\nТекущие шаги: нет");
        }
        else
        {
            for (var i = 0; i < status.CurrentSteps.Count; i++)
            {
                rows.Add(
                    new BoundedRow(
                        i == 0 ? "Текущие шаги:" : null,
                        FormatStepRow(status.CurrentSteps[i])
                    )
                );
            }
        }

        if (status.NextSteps.Count > 0)
        {
            for (var i = 0; i < status.NextSteps.Count; i++)
            {
                rows.Add(
                    new BoundedRow(
                        i == 0 ? "Следующие шаги:" : null,
                        FormatStepRow(status.NextSteps[i])
                    )
                );
            }
        }

        var kept = AppendBoundedRows(builder, rows, FormatStepsTruncationNotice);
        if (status.NextSteps.Count == 0 && kept == rows.Count)
        {
            const string noNextSteps = "\nСледующие шаги: нет";
            if (builder.Length + noNextSteps.Length <= MaxMessageUtf16Length)
            {
                builder.Append(noNextSteps);
            }
        }

        return builder.ToString();
    }

    private static string FormatStepRow(BrewDayStepStatus step)
    {
        var name = TelegramSlashReplyTextNormalizer.NormalizeSingleLine(step.Name, defaultName);
        var stepStatus = LocalizeStepStatus(step.Status);
        var timing = FormatStepTiming(step.RemainingSeconds, step.IsOverdue);

        if (timing is null)
        {
            return string.Create(CultureInfo.InvariantCulture, $"- {name} ({stepStatus})");
        }

        return string.Create(CultureInfo.InvariantCulture, $"- {name} ({stepStatus}, {timing})");
    }

    private static string? FormatStepTiming(long? remainingSeconds, bool isOverdue)
    {
        if (isOverdue)
        {
            if (remainingSeconds is < 0)
            {
                var overdueMagnitude = unchecked((ulong)0 - (ulong)remainingSeconds.Value);
                return string.Create(
                    CultureInfo.InvariantCulture,
                    $"просрочено (на {overdueMagnitude} с)"
                );
            }

            return "просрочено";
        }

        if (remainingSeconds is null)
        {
            return null;
        }

        return string.Create(CultureInfo.InvariantCulture, $"осталось {remainingSeconds.Value} с");
    }

    private static string FormatTimers(BrewDayTimersView timers)
    {
        var asOf = FormatUtc(timers.AsOfUtc);
        if (timers.TotalCount == 0 && timers.Offset == 0 && timers.Items.Count == 0)
        {
            return string.Create(
                CultureInfo.InvariantCulture,
                $"Напоминания (на {asOf}):\nАктивных напоминаний нет."
            );
        }

        if (timers.Items.Count == 0)
        {
            return string.Create(
                CultureInfo.InvariantCulture,
                $"Напоминания (на {asOf}):\nПоказано: 0 из {timers.TotalCount} (смещение {timers.Offset}). На этой странице записей нет."
            );
        }

        var builder = new StringBuilder();
        builder.Append("Напоминания (на ");
        builder.Append(asOf);
        if (timers.IsPartial)
        {
            var start = (long)timers.Offset + 1;
            var end = (long)timers.Offset + timers.Items.Count;
            builder.Append(", страница: ");
            builder.Append(start.ToString(CultureInfo.InvariantCulture));
            builder.Append('–');
            builder.Append(end.ToString(CultureInfo.InvariantCulture));
            builder.Append(" из ");
            builder.Append(timers.TotalCount.ToString(CultureInfo.InvariantCulture));
            if (timers.HasMore)
            {
                builder.Append(" (есть ещё)");
            }
        }
        else
        {
            builder.Append(", всего: ");
            builder.Append(timers.TotalCount.ToString(CultureInfo.InvariantCulture));
        }

        builder.Append("):");

        var rows = new BoundedRow[timers.Items.Count];
        for (var i = 0; i < timers.Items.Count; i++)
        {
            var item = timers.Items[i];
            var kind = LocalizeReminderKind(item.Kind);
            var dueAt = FormatUtc(item.NextDueAtUtc);
            var dueState = item.IsDue ? "к выполнению" : "ожидается";
            var origin = item.IsVirtual ? "прогноз" : "сохранённое";
            rows[i] = new BoundedRow(
                null,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"- {kind} — {dueAt} ({dueState}, {origin})"
                )
            );
        }

        AppendBoundedRows(builder, rows, FormatRowsTruncationNotice);
        return builder.ToString();
    }

    private static string FormatStock(InventoryDetailedPage page)
    {
        if (page.TotalRows == 0 && page.Query.Offset == 0 && page.Items.Count == 0 && !page.HasMore)
        {
            return "Остатки:\nСклад пуст.";
        }

        if (page.Items.Count == 0)
        {
            return string.Create(
                CultureInfo.InvariantCulture,
                $"Остатки:\nПоказано: 0 из {page.TotalRows} (смещение {page.Query.Offset}). На этой странице позиций нет."
            );
        }

        var builder = new StringBuilder();
        var isPartial = page.Query.Offset > 0 || page.HasMore || page.Items.Count < page.TotalRows;
        if (isPartial)
        {
            var start = (long)page.Query.Offset + 1;
            var end = (long)page.Query.Offset + page.Items.Count;
            builder.Append("Остатки (страница: ");
            builder.Append(start.ToString(CultureInfo.InvariantCulture));
            builder.Append('–');
            builder.Append(end.ToString(CultureInfo.InvariantCulture));
            builder.Append(" из ");
            builder.Append(page.TotalRows.ToString(CultureInfo.InvariantCulture));
            if (page.HasMore)
            {
                builder.Append(" (есть ещё)");
            }

            builder.Append("):");
        }
        else
        {
            builder.Append("Остатки (всего позиций: ");
            builder.Append(page.TotalRows.ToString(CultureInfo.InvariantCulture));
            builder.Append("):");
        }

        var rows = new BoundedRow[page.Items.Count];
        for (var i = 0; i < page.Items.Count; i++)
        {
            var item = page.Items[i];
            var name = TelegramSlashReplyTextNormalizer.NormalizeSingleLine(item.Name, defaultName);
            var unit = TelegramSlashReplyTextNormalizer.NormalizeSingleLine(item.Unit, defaultUnit);
            var amount = FormatRussianDecimal(item.Amount);
            var packages = item.PackageCount.ToString(CultureInfo.InvariantCulture);
            rows[i] = new BoundedRow(
                null,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"- {name}: {amount} {unit} (уп.: {packages})"
                )
            );
        }

        AppendBoundedRows(builder, rows, FormatRowsTruncationNotice);
        return builder.ToString();
    }

    private static int AppendBoundedRows(
        StringBuilder builder,
        IReadOnlyList<BoundedRow> rows,
        Func<int, string> formatNotice
    )
    {
        var kept = 0;
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var remainingAfterThis = rows.Count - i - 1;
            var reserve = remainingAfterThis > 0 ? 1 + formatNotice(remainingAfterThis).Length : 0;
            var headerLength = row.SectionHeader is null ? 0 : 1 + row.SectionHeader.Length;
            var addition = headerLength + 1 + row.Text.Length;

            if (builder.Length + addition + reserve > MaxMessageUtf16Length)
            {
                break;
            }

            if (row.SectionHeader is not null)
            {
                builder.Append('\n');
                builder.Append(row.SectionHeader);
            }

            builder.Append('\n');
            builder.Append(row.Text);
            kept++;
        }

        if (kept < rows.Count)
        {
            builder.Append('\n');
            builder.Append(formatNotice(rows.Count - kept));
        }

        return kept;
    }

    private static string FormatStepsTruncationNotice(int omittedCount) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"… (не показано шагов: {omittedCount}, лимит длины сообщения)"
        );

    private static string FormatRowsTruncationNotice(int omittedCount) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"… (не показано строк: {omittedCount}, лимит длины сообщения)"
        );

    private static string FormatUtc(DateTimeOffset value) =>
        value.ToUniversalTime().ToString(utcTimestampFormat, CultureInfo.InvariantCulture);

    private static string FormatRussianDecimal(decimal value) =>
        value.ToString(CultureInfo.InvariantCulture).Replace('.', ',');

    private static string LocalizeSessionStage(string? code) =>
        code switch
        {
            "Brewing" => "Варка",
            "Fermenting" => "Брожение",
            "Packaging" => "Розлив",
            "Completed" => "Завершена",
            "Cancelled" => "Отменена",
            _ => "Неизвестный этап",
        };

    private static string LocalizeStepStatus(string? code) =>
        code switch
        {
            "Pending" => "Ожидает",
            "Active" => "Идёт",
            "Completed" => "Завершён",
            "Skipped" => "Пропущен",
            "Cancelled" => "Отменён",
            _ => "Неизвестно",
        };

    private static string LocalizeReminderKind(string? code) =>
        code switch
        {
            "StepDue" => "Проверка шага",
            "MashPh" => "pH затора",
            "WaterSalts" => "Соли для воды",
            "BoilGravity" => "Плотность кипячения",
            "FinalWortGravity" => "Конечная плотность сусла",
            "IodineTest" => "Йодная проба",
            "PlanOverdue" => "Просроченный старт плана",
            "Custom" => "Пользовательское напоминание",
            _ => "Напоминание",
        };

    private readonly record struct BoundedRow(string? SectionHeader, string Text);
}

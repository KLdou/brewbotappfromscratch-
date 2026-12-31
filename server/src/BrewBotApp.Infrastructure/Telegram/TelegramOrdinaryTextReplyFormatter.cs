using BrewBotApp.Application.Communication.Turns;

namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Formats metered ordinary inventory turn outcomes as safe bounded plain-text Russian replies.
/// </summary>
internal static class TelegramOrdinaryTextReplyFormatter
{
    private const string invalidOutputReply =
        "Не удалось сформировать безопасный ответ. Попробуйте переформулировать вопрос.";
    private const string modelFailedReply = "Не удалось обработать запрос. Попробуйте позже.";
    private const string tokenBudgetExhaustedReply =
        "Не удалось обработать запрос: лимит токенов исчерпан.";
    private const string iterationLimitExceededReply =
        "Запрос не завершён: превышен лимит шагов обработки. Попробуйте уточнить вопрос.";
    private const string proposalRejectedReply =
        "Не удалось выполнить запрос с текущими ограничениями. Попробуйте переформулировать вопрос.";
    private const string clarificationRequiredReply =
        "Нужно уточнение: укажите более конкретный ингредиент или вопрос.";
    private const string applicationFailedReply = "Данные сейчас недоступны. Попробуйте позже.";

    private static readonly string[] lineBreaks = ["\r\n", "\n", "\r"];

    public static string? TryFormat(Guid expectedInboxId, InventoryTextTurnResult? result)
    {
        if (
            expectedInboxId == Guid.Empty
            || result is null
            || result.CorrelationId != expectedInboxId
            || result.CommittedReceipt is not null
        )
        {
            return null;
        }

        return result.Outcome switch
        {
            InventoryTurnOutcome.TextReply => FormatReplyText(result.ReplyText),
            InventoryTurnOutcome.ModelFailed => modelFailedReply,
            InventoryTurnOutcome.TokenBudgetExhausted => tokenBudgetExhaustedReply,
            InventoryTurnOutcome.IterationLimitExceeded => iterationLimitExceededReply,
            InventoryTurnOutcome.ProposalRejected => proposalRejectedReply,
            InventoryTurnOutcome.ClarificationRequired => clarificationRequiredReply,
            InventoryTurnOutcome.ApplicationFailed => applicationFailedReply,
            _ => null,
        };
    }

    private static string FormatReplyText(string? rawText)
    {
        if (rawText is null || !TelegramPlainTextSendRequest.IsValidPlainText(rawText))
        {
            return invalidOutputReply;
        }

        var lines = rawText.Split(
            TelegramOrdinaryTextReplyFormatter.lineBreaks,
            StringSplitOptions.None
        );
        var normalizedLines = new List<string>(lines.Length);
        foreach (var line in lines)
        {
            var normalizedLine = TelegramSlashReplyTextNormalizer.NormalizeSingleLine(
                line,
                string.Empty
            );
            if (normalizedLine.Length > 0)
            {
                normalizedLines.Add(normalizedLine);
            }
        }

        if (normalizedLines.Count == 0)
        {
            return invalidOutputReply;
        }

        var combined = string.Join('\n', normalizedLines);
        return TelegramPlainTextSendRequest.IsValidPlainText(combined)
            ? combined
            : invalidOutputReply;
    }
}

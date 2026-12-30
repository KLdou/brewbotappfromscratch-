using System.Globalization;
using System.Reflection;
using System.Text;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.BrewSessions.Queries;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Communication.BrewDay;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Notifications;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Infrastructure.Telegram;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BrewBotApp.Infrastructure.Tests.Telegram;

public sealed class TelegramSlashReplyFormatterTests
{
    private const string botKey = "brew-bot";
    private const long senderUserId = 880001L;
    private const long telegramMessageId = 92001L;
    private const string unusedConnectionString =
        "Host=localhost;Database=unused_reply_test;Username=unused";

    private static readonly Guid inboxId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid otherInboxId = Guid.Parse("99999999-8888-7777-6666-555555555555");
    private static readonly Guid userId = Guid.Parse("aaaaaaaa-1111-2222-3333-bbbbbbbbbbbb");
    private static readonly Guid identityId = Guid.Parse("cccccccc-1111-2222-3333-dddddddddddd");
    private static readonly Guid sessionId = Guid.Parse("eeeeeeee-1111-2222-3333-ffffffffffff");
    private static readonly Guid stepId1 = Guid.Parse("12345678-1111-1111-1111-111111111111");
    private static readonly Guid stepId2 = Guid.Parse("12345678-2222-2222-2222-222222222222");
    private static readonly Guid notificationId = Guid.Parse(
        "abcdef01-2345-6789-abcd-ef0123456789"
    );
    private static readonly Guid canonicalId = Guid.Parse("fedcba98-7654-3210-fedc-ba9876543210");
    private static readonly Guid packageItemId = Guid.Parse("0f1e2d3c-4b5a-6978-8796-a5b4c3d2e1f0");
    private static readonly Guid leaseToken = Guid.Parse("77777777-6666-5555-4444-333333333333");
    private static readonly Guid messageId = Guid.Parse("44444444-5555-6666-7777-888888888888");
    private static readonly Guid conversationId = Guid.Parse(
        "22222222-3333-4444-5555-666666666666"
    );
    private static readonly DateTimeOffset baseUtc = new(2026, 12, 30, 14, 15, 16, TimeSpan.Zero);
    private static readonly TimeSpan leaseDuration = TimeSpan.FromMinutes(2);

    [Fact]
    public void Formatter_is_internal_static_with_expected_signature_and_limit()
    {
        var type = typeof(TelegramSlashReplyFormatter);
        Assert.False(type.IsPublic);
        Assert.True(type.IsAbstract && type.IsSealed);
        Assert.Equal(4096, TelegramSlashReplyFormatter.MaxMessageUtf16Length);

        var method = type.GetMethod(
            nameof(TelegramSlashReplyFormatter.TryFormat),
            BindingFlags.Public | BindingFlags.Static
        );
        Assert.NotNull(method);
        Assert.Equal(typeof(string), method.ReturnType);
        Assert.Equal(
            [typeof(Guid), typeof(BrewDaySlashRouteResult)],
            method.GetParameters().Select(p => p.ParameterType).ToArray()
        );
    }

    [Fact]
    public void TryFormat_returns_null_for_empty_or_mismatched_correlation_and_null_result()
    {
        var unsupported = BrewDaySlashRouteResult.UnsupportedSlashCommand(inboxId);

        Assert.Null(TelegramSlashReplyFormatter.TryFormat(Guid.Empty, unsupported));
        Assert.Null(TelegramSlashReplyFormatter.TryFormat(inboxId, null));
        Assert.Null(TelegramSlashReplyFormatter.TryFormat(otherInboxId, unsupported));

        var innerMismatchRead = BrewDaySlashRouteResult.FromBrewDayRead(
            new BrewDayReadResult(BrewDayReadOutcome.SessionSelectionRequired, otherInboxId)
        );
        Assert.Null(TelegramSlashReplyFormatter.TryFormat(inboxId, innerMismatchRead));

        var forgedOuterRead = CreateRouteResult(
            BrewDaySlashRouteOutcome.BrewDayRead,
            inboxId,
            new BrewDayReadResult(BrewDayReadOutcome.SessionSelectionRequired, otherInboxId),
            null
        );
        Assert.Null(TelegramSlashReplyFormatter.TryFormat(inboxId, forgedOuterRead));

        var forgedOuterTurn = CreateRouteResult(
            BrewDaySlashRouteOutcome.InventoryTurn,
            inboxId,
            null,
            CreateInventoryResult(InventoryTurnOutcome.ApplicationFailed, otherInboxId)
        );
        Assert.Null(TelegramSlashReplyFormatter.TryFormat(inboxId, forgedOuterTurn));
    }

    [Fact]
    public void TryFormat_returns_null_for_non_commands_auth_denied_unsupported_update_and_non_reply_turn_outcomes()
    {
        Assert.Null(
            TelegramSlashReplyFormatter.TryFormat(
                inboxId,
                BrewDaySlashRouteResult.NotACommand(inboxId)
            )
        );

        foreach (
            var outcome in new[]
            {
                BrewDayReadOutcome.Unhandled,
                BrewDayReadOutcome.AuthenticationRequired,
                BrewDayReadOutcome.PermissionDenied,
                BrewDayReadOutcome.UnsupportedUpdateKind,
                BrewDayReadOutcome.InvalidRequest,
                (BrewDayReadOutcome)999,
            }
        )
        {
            var route = BrewDaySlashRouteResult.FromBrewDayRead(
                new BrewDayReadResult(outcome, inboxId)
            );
            Assert.Null(TelegramSlashReplyFormatter.TryFormat(inboxId, route));
        }

        foreach (
            var outcome in new[]
            {
                InventoryTurnOutcome.TextReply,
                InventoryTurnOutcome.ReceiptCommitted,
                InventoryTurnOutcome.AuthenticationRequired,
                InventoryTurnOutcome.PermissionDenied,
                InventoryTurnOutcome.UnsupportedUpdateKind,
                InventoryTurnOutcome.UnsupportedCommand,
                InventoryTurnOutcome.InvalidRequest,
                InventoryTurnOutcome.ProposalRejected,
                InventoryTurnOutcome.ModelFailed,
                InventoryTurnOutcome.TokenBudgetExhausted,
                InventoryTurnOutcome.IterationLimitExceeded,
                InventoryTurnOutcome.ClarificationRequired,
                (InventoryTurnOutcome)999,
            }
        )
        {
            var route = BrewDaySlashRouteResult.FromInventoryTurn(
                CreateInventoryResult(outcome, inboxId, replyText: "ARBITRARY_SECRET_TEXT")
            );
            Assert.Null(TelegramSlashReplyFormatter.TryFormat(inboxId, route));
        }

        var unknownRoute = CreateRouteResult((BrewDaySlashRouteOutcome)999, inboxId, null, null);
        Assert.Null(TelegramSlashReplyFormatter.TryFormat(inboxId, unknownRoute));
    }

    [Fact]
    public void TryFormat_returns_null_for_inconsistent_variants_and_missing_or_invalid_data()
    {
        var readResult = new BrewDayReadResult(
            BrewDayReadOutcome.SessionSelectionRequired,
            inboxId
        );
        var invResult = CreateInventoryResult(InventoryTurnOutcome.ApplicationFailed, inboxId);

        // Wrong or mixed child payloads on outer route
        Assert.Null(
            TelegramSlashReplyFormatter.TryFormat(
                inboxId,
                CreateRouteResult(BrewDaySlashRouteOutcome.BrewDayRead, inboxId, null, null)
            )
        );
        Assert.Null(
            TelegramSlashReplyFormatter.TryFormat(
                inboxId,
                CreateRouteResult(
                    BrewDaySlashRouteOutcome.BrewDayRead,
                    inboxId,
                    readResult,
                    invResult
                )
            )
        );
        Assert.Null(
            TelegramSlashReplyFormatter.TryFormat(
                inboxId,
                CreateRouteResult(BrewDaySlashRouteOutcome.InventoryTurn, inboxId, null, null)
            )
        );
        Assert.Null(
            TelegramSlashReplyFormatter.TryFormat(
                inboxId,
                CreateRouteResult(
                    BrewDaySlashRouteOutcome.InventoryTurn,
                    inboxId,
                    readResult,
                    invResult
                )
            )
        );
        Assert.Null(
            TelegramSlashReplyFormatter.TryFormat(
                inboxId,
                CreateRouteResult(
                    BrewDaySlashRouteOutcome.UnsupportedSlashCommand,
                    inboxId,
                    readResult,
                    null
                )
            )
        );
        Assert.Null(
            TelegramSlashReplyFormatter.TryFormat(
                inboxId,
                CreateRouteResult(
                    BrewDaySlashRouteOutcome.UnsupportedSlashCommand,
                    inboxId,
                    null,
                    invResult
                )
            )
        );

        // Inconsistent BrewDayRead payloads
        var validStatus = CreateStatusView();
        var validTimers = CreateTimersView([CreateTimerItem()]);
        Assert.Null(
            TelegramSlashReplyFormatter.TryFormat(
                inboxId,
                BrewDaySlashRouteResult.FromBrewDayRead(
                    new BrewDayReadResult(BrewDayReadOutcome.Status, inboxId, Status: null)
                )
            )
        );
        Assert.Null(
            TelegramSlashReplyFormatter.TryFormat(
                inboxId,
                BrewDaySlashRouteResult.FromBrewDayRead(
                    new BrewDayReadResult(
                        BrewDayReadOutcome.Status,
                        inboxId,
                        Status: validStatus,
                        Timers: validTimers
                    )
                )
            )
        );
        Assert.Null(
            TelegramSlashReplyFormatter.TryFormat(
                inboxId,
                BrewDaySlashRouteResult.FromBrewDayRead(
                    new BrewDayReadResult(
                        BrewDayReadOutcome.Status,
                        inboxId,
                        Status: validStatus with
                        {
                            BrewSessionId = Guid.Empty,
                        }
                    )
                )
            )
        );
        Assert.Null(
            TelegramSlashReplyFormatter.TryFormat(
                inboxId,
                BrewDaySlashRouteResult.FromBrewDayRead(
                    new BrewDayReadResult(
                        BrewDayReadOutcome.Status,
                        inboxId,
                        Status: validStatus with
                        {
                            CompletedStepCount = 4,
                            TotalStepCount = 3,
                        }
                    )
                )
            )
        );
        Assert.Null(
            TelegramSlashReplyFormatter.TryFormat(
                inboxId,
                BrewDaySlashRouteResult.FromBrewDayRead(
                    new BrewDayReadResult(
                        BrewDayReadOutcome.Status,
                        inboxId,
                        Status: validStatus with
                        {
                            CurrentSteps =
                            [
                                new BrewDayStepStatus(Guid.Empty, "Шаг", "Active", null, false),
                            ],
                        }
                    )
                )
            )
        );
        Assert.Null(
            TelegramSlashReplyFormatter.TryFormat(
                inboxId,
                BrewDaySlashRouteResult.FromBrewDayRead(
                    new BrewDayReadResult(
                        BrewDayReadOutcome.SessionSelectionRequired,
                        inboxId,
                        Status: validStatus
                    )
                )
            )
        );

        // Inconsistent Timers payloads
        Assert.Null(
            TelegramSlashReplyFormatter.TryFormat(
                inboxId,
                BrewDaySlashRouteResult.FromBrewDayRead(
                    new BrewDayReadResult(BrewDayReadOutcome.Timers, inboxId, Timers: null)
                )
            )
        );
        Assert.Null(
            TelegramSlashReplyFormatter.TryFormat(
                inboxId,
                BrewDaySlashRouteResult.FromBrewDayRead(
                    new BrewDayReadResult(
                        BrewDayReadOutcome.Timers,
                        inboxId,
                        Status: validStatus,
                        Timers: validTimers
                    )
                )
            )
        );
        Assert.Null(
            TelegramSlashReplyFormatter.TryFormat(
                inboxId,
                BrewDaySlashRouteResult.FromBrewDayRead(
                    new BrewDayReadResult(
                        BrewDayReadOutcome.Timers,
                        inboxId,
                        Timers: validTimers with
                        {
                            IsPartial = true,
                        }
                    )
                )
            )
        );
        Assert.Null(
            TelegramSlashReplyFormatter.TryFormat(
                inboxId,
                BrewDaySlashRouteResult.FromBrewDayRead(
                    new BrewDayReadResult(
                        BrewDayReadOutcome.Timers,
                        inboxId,
                        Timers: validTimers with
                        {
                            HasMore = true,
                        }
                    )
                )
            )
        );
        Assert.Null(
            TelegramSlashReplyFormatter.TryFormat(
                inboxId,
                BrewDaySlashRouteResult.FromBrewDayRead(
                    new BrewDayReadResult(
                        BrewDayReadOutcome.Timers,
                        inboxId,
                        Timers: new BrewDayTimersView(
                            sessionId,
                            baseUtc,
                            TotalCount: 2,
                            Offset: 0,
                            Limit: 10,
                            IsEmpty: false,
                            IsPartial: true,
                            HasMore: true,
                            Items: []
                        )
                    )
                )
            )
        );
        Assert.Null(
            TelegramSlashReplyFormatter.TryFormat(
                inboxId,
                BrewDaySlashRouteResult.FromBrewDayRead(
                    new BrewDayReadResult(
                        BrewDayReadOutcome.Timers,
                        inboxId,
                        Timers: validTimers with
                        {
                            Items = [null!],
                        }
                    )
                )
            )
        );

        // Inconsistent StockDetailed payloads
        Assert.Null(
            TelegramSlashReplyFormatter.TryFormat(
                inboxId,
                BrewDaySlashRouteResult.FromInventoryTurn(
                    CreateInventoryResult(
                        InventoryTurnOutcome.StockDetailed,
                        inboxId,
                        detailedPage: null
                    )
                )
            )
        );
        var validStock = CreateStockPage([CreateBalance("Пилснер", 5.25m, "кг", 2)]);
        Assert.Null(
            TelegramSlashReplyFormatter.TryFormat(
                inboxId,
                BrewDaySlashRouteResult.FromInventoryTurn(
                    CreateInventoryResult(
                        InventoryTurnOutcome.StockDetailed,
                        inboxId,
                        detailedPage: validStock with
                        {
                            HasMore = true,
                        }
                    )
                )
            )
        );
        Assert.Null(
            TelegramSlashReplyFormatter.TryFormat(
                inboxId,
                BrewDaySlashRouteResult.FromInventoryTurn(
                    CreateInventoryResult(
                        InventoryTurnOutcome.StockDetailed,
                        inboxId,
                        detailedPage: validStock with
                        {
                            Items = [CreateBalance("Пилснер", 1m, "кг", -1)],
                        }
                    )
                )
            )
        );
        Assert.Null(
            TelegramSlashReplyFormatter.TryFormat(
                inboxId,
                BrewDaySlashRouteResult.FromInventoryTurn(
                    CreateInventoryResult(
                        InventoryTurnOutcome.StockDetailed,
                        inboxId,
                        detailedPage: validStock with
                        {
                            Items = [null!],
                        }
                    )
                )
            )
        );
        Assert.Null(
            TelegramSlashReplyFormatter.TryFormat(
                inboxId,
                BrewDaySlashRouteResult.FromInventoryTurn(
                    CreateInventoryResult(
                        InventoryTurnOutcome.StockDetailed,
                        inboxId,
                        detailedPage: new InventoryDetailedPage(
                            [],
                            new InventoryDetailedQuery(Offset: 0, Limit: 50),
                            TotalRows: 1,
                            HasMore: true
                        )
                    )
                )
            )
        );
    }

    [Fact]
    public void TryFormat_unsupported_slash_lists_available_commands_concisely()
    {
        var text = TelegramSlashReplyFormatter.TryFormat(
            inboxId,
            BrewDaySlashRouteResult.UnsupportedSlashCommand(inboxId)
        );

        Assert.NotNull(text);
        Assert.Contains("/status", text, StringComparison.Ordinal);
        Assert.Contains("/timers", text, StringComparison.Ordinal);
        Assert.Contains("/stock", text, StringComparison.Ordinal);
        Assert.True(text.Length <= TelegramSlashReplyFormatter.MaxMessageUtf16Length);
    }

    [Fact]
    public void TryFormat_failures_return_generic_unavailable_without_diagnostic_or_internal_leaks()
    {
        var queryFailed = BrewDaySlashRouteResult.FromBrewDayRead(
            new BrewDayReadResult(
                BrewDayReadOutcome.QueryFailed,
                inboxId,
                QueryFailureKind: QueryFailureKind.InvalidData
            )
        );
        var invalidResponse = BrewDaySlashRouteResult.FromBrewDayRead(
            new BrewDayReadResult(BrewDayReadOutcome.InvalidQueryResponse, inboxId)
        );
        var appFailed = BrewDaySlashRouteResult.FromInventoryTurn(
            CreateInventoryResult(
                InventoryTurnOutcome.ApplicationFailed,
                inboxId,
                replyText: "SECRET_REPLY_TRACE",
                queryError: new QueryError(QueryFailureKind.InvalidData, "SQLSTATE_28P01_SECRET"),
                commandError: new CommandError(CommandFailureKind.Conflict, "COMMAND_CODE_SECRET")
            )
        );

        foreach (var route in new[] { queryFailed, invalidResponse, appFailed })
        {
            var text = TelegramSlashReplyFormatter.TryFormat(inboxId, route);
            Assert.NotNull(text);
            Assert.Contains("недоступ", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("InvalidData", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Conflict", text, StringComparison.Ordinal);
            Assert.DoesNotContain("SECRET", text, StringComparison.Ordinal);
            Assert.DoesNotContain("SQLSTATE", text, StringComparison.Ordinal);
            Assert.DoesNotContain("COMMAND_CODE", text, StringComparison.Ordinal);
            Assert.DoesNotContain(inboxId.ToString("D"), text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void TryFormat_session_selection_required_asks_which_brew_session_to_use()
    {
        var route = BrewDaySlashRouteResult.FromBrewDayRead(
            new BrewDayReadResult(BrewDayReadOutcome.SessionSelectionRequired, inboxId)
        );

        var text = TelegramSlashReplyFormatter.TryFormat(inboxId, route);
        Assert.NotNull(text);
        Assert.Contains("варк", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(inboxId.ToString("D"), text, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("Brewing", "Варка")]
    [InlineData("Fermenting", "Брожение")]
    [InlineData("Packaging", "Розлив")]
    [InlineData("Completed", "Завершена")]
    [InlineData("Cancelled", "Отменена")]
    [InlineData("CUSTOM_UNKNOWN_STAGE", "Неизвестный этап")]
    public void TryFormat_status_localizes_stage_and_neutralizes_unknown_code(
        string stageCode,
        string expectedRussian
    )
    {
        var view = CreateStatusView(status: stageCode);
        var route = BrewDaySlashRouteResult.FromBrewDayRead(
            new BrewDayReadResult(BrewDayReadOutcome.Status, inboxId, Status: view)
        );

        var text = TelegramSlashReplyFormatter.TryFormat(inboxId, route);
        Assert.NotNull(text);
        Assert.Contains(expectedRussian, text, StringComparison.Ordinal);
        if (stageCode == "CUSTOM_UNKNOWN_STAGE")
        {
            Assert.DoesNotContain("CUSTOM_UNKNOWN_STAGE", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TryFormat_status_renders_counts_steps_remaining_seconds_overdue_and_hides_ids()
    {
        var view = new BrewDayStatusView(
            BrewSessionId: sessionId,
            Status: "Brewing",
            CompletedStepCount: 2,
            TotalStepCount: 5,
            CurrentSteps:
            [
                new BrewDayStepStatus(stepId1, "Затирание <65C>", "Active", 300, false),
                new BrewDayStepStatus(stepId2, "Пауза йодная", "Active", -45, true),
                new BrewDayStepStatus(Guid.NewGuid(), "Контроль без таймера", "Active", null, true),
                new BrewDayStepStatus(
                    Guid.NewGuid(),
                    "Долгий overdue",
                    "MYSTERY_STEP",
                    long.MinValue,
                    true
                ),
            ],
            NextSteps:
            [
                new BrewDayStepStatus(Guid.NewGuid(), "Кипячение", "Pending", null, false),
                new BrewDayStepStatus(Guid.NewGuid(), "Охлаждение", "Skipped", 120, false),
            ]
        );

        var text = TelegramSlashReplyFormatter.TryFormat(
            inboxId,
            BrewDaySlashRouteResult.FromBrewDayRead(
                new BrewDayReadResult(BrewDayReadOutcome.Status, inboxId, Status: view)
            )
        );

        Assert.NotNull(text);
        Assert.Contains("2/5", text, StringComparison.Ordinal);
        Assert.Contains("Затирание <65C>", text, StringComparison.Ordinal);
        Assert.DoesNotContain("&lt;", text, StringComparison.Ordinal);
        Assert.Contains("300", text, StringComparison.Ordinal);
        Assert.Contains("просрочено", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("45", text, StringComparison.Ordinal);
        Assert.Contains("9223372036854775808", text, StringComparison.Ordinal);
        Assert.Contains("Кипячение", text, StringComparison.Ordinal);
        Assert.Contains("Охлаждение", text, StringComparison.Ordinal);
        Assert.Contains("Пропущен", text, StringComparison.Ordinal);
        Assert.Contains("Неизвестно", text, StringComparison.Ordinal);
        Assert.DoesNotContain("MYSTERY_STEP", text, StringComparison.Ordinal);
        Assert.DoesNotContain("завершён", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(sessionId.ToString("D"), text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(stepId1.ToString("D"), text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(stepId2.ToString("D"), text, StringComparison.OrdinalIgnoreCase);

        // No fabricated time when RemainingSeconds is null
        var lines = text.Split('\n');
        var noTimerLine = Assert.Single(
            lines,
            l => l.Contains("Контроль без таймера", StringComparison.Ordinal)
        );
        Assert.Contains("просрочено", noTimerLine, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("0 с", noTimerLine, StringComparison.Ordinal);
    }

    [Fact]
    public void TryFormat_status_prefers_overdue_flag_over_clamped_or_positive_remaining_and_keeps_non_overdue_zero()
    {
        var view = new BrewDayStatusView(
            BrewSessionId: sessionId,
            Status: "Brewing",
            CompletedStepCount: 1,
            TotalStepCount: 4,
            CurrentSteps:
            [
                new BrewDayStepStatus(Guid.NewGuid(), "Просрочен с нулём", "Active", 0, true),
                new BrewDayStepStatus(Guid.NewGuid(), "Просрочен с плюсом", "Active", 120, true),
                new BrewDayStepStatus(Guid.NewGuid(), "Не просрочен с нулём", "Active", 0, false),
            ],
            NextSteps: []
        );

        var text = TelegramSlashReplyFormatter.TryFormat(
            inboxId,
            BrewDaySlashRouteResult.FromBrewDayRead(
                new BrewDayReadResult(BrewDayReadOutcome.Status, inboxId, Status: view)
            )
        );

        Assert.NotNull(text);
        var lines = text.Split('\n');

        var clampedOverdueLine = Assert.Single(
            lines,
            l => l.Contains("Просрочен с нулём", StringComparison.Ordinal)
        );
        Assert.Contains("просрочено", clampedOverdueLine, StringComparison.Ordinal);
        Assert.DoesNotContain("осталось", clampedOverdueLine, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("0 с", clampedOverdueLine, StringComparison.Ordinal);

        var positiveOverdueLine = Assert.Single(
            lines,
            l => l.Contains("Просрочен с плюсом", StringComparison.Ordinal)
        );
        Assert.Contains("просрочено", positiveOverdueLine, StringComparison.Ordinal);
        Assert.DoesNotContain("осталось", positiveOverdueLine, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("120", positiveOverdueLine, StringComparison.Ordinal);

        var nonOverdueZeroLine = Assert.Single(
            lines,
            l => l.Contains("Не просрочен с нулём", StringComparison.Ordinal)
        );
        Assert.Contains("осталось 0 с", nonOverdueZeroLine, StringComparison.Ordinal);
        Assert.DoesNotContain("просрочено", nonOverdueZeroLine, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TryFormat_timers_renders_utc_localized_kinds_due_virtual_vs_persisted_order_and_no_sent_claims()
    {
        var nonUtcAsOf = new DateTimeOffset(2026, 12, 30, 17, 15, 16, TimeSpan.FromHours(3)); // 14:15:16 UTC
        var due1 = new DateTimeOffset(2026, 12, 30, 14, 30, 0, TimeSpan.Zero);
        var due2 = new DateTimeOffset(2026, 12, 30, 18, 0, 0, TimeSpan.FromHours(2)); // 16:00:00 UTC

        var items = new[]
        {
            new BrewDayTimerItem("MashPh", stepId1, "Sent", due1, due1, true, notificationId),
            new BrewDayTimerItem("StepDue", stepId2, "Pending", due2, due2, false, null),
            new BrewDayTimerItem("WaterSalts", null, "Pending", due2, due2, false, null),
            new BrewDayTimerItem("BoilGravity", null, "Pending", due2, due2, false, null),
            new BrewDayTimerItem("FinalWortGravity", null, "Pending", due2, due2, false, null),
            new BrewDayTimerItem("IodineTest", null, "Pending", due2, due2, false, null),
            new BrewDayTimerItem("PlanOverdue", null, "Pending", due2, due2, true, null),
            new BrewDayTimerItem("Custom", null, "Pending", due2, due2, false, null),
            new BrewDayTimerItem(
                "UNKNOWN_TIMER_KIND",
                null,
                "Sent",
                due2,
                due2,
                false,
                notificationId
            ),
        };

        var view = new BrewDayTimersView(
            sessionId,
            nonUtcAsOf,
            TotalCount: 20,
            Offset: 5,
            Limit: 10,
            IsEmpty: false,
            IsPartial: true,
            HasMore: true,
            Items: items
        );

        var text = TelegramSlashReplyFormatter.TryFormat(
            inboxId,
            BrewDaySlashRouteResult.FromBrewDayRead(
                new BrewDayReadResult(BrewDayReadOutcome.Timers, inboxId, Timers: view)
            )
        );

        Assert.NotNull(text);
        Assert.Contains("2026-12-30 14:15:16 UTC", text, StringComparison.Ordinal);
        Assert.Contains("2026-12-30 14:30:00 UTC", text, StringComparison.Ordinal);
        Assert.Contains("2026-12-30 16:00:00 UTC", text, StringComparison.Ordinal);
        Assert.Contains("6–14 из 20", text, StringComparison.Ordinal);
        Assert.Contains("сохранённое", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("прогноз", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("к выполнению", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ожидается", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("UNKNOWN_TIMER_KIND", text, StringComparison.Ordinal);
        Assert.DoesNotContain("отправлен", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("доставлен", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(sessionId.ToString("D"), text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(stepId1.ToString("D"), text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(
            notificationId.ToString("D"),
            text,
            StringComparison.OrdinalIgnoreCase
        );

        // Verify order preserved
        var mashIndex = text.IndexOf("pH затора", StringComparison.Ordinal);
        var stepDueIndex = text.IndexOf("Проверка шага", StringComparison.Ordinal);
        var saltsIndex = text.IndexOf("Соли для воды", StringComparison.Ordinal);
        var boilIndex = text.IndexOf("Плотность кипячения", StringComparison.Ordinal);
        var finalWortIndex = text.IndexOf("Конечная плотность сусла", StringComparison.Ordinal);
        var iodineIndex = text.IndexOf("Йодная проба", StringComparison.Ordinal);
        var planOverdueIndex = text.IndexOf("Просроченный старт плана", StringComparison.Ordinal);
        var customIndex = text.IndexOf("Пользовательское напоминание", StringComparison.Ordinal);
        Assert.True(
            mashIndex >= 0
                && mashIndex < stepDueIndex
                && stepDueIndex < saltsIndex
                && saltsIndex < boilIndex
                && boilIndex < finalWortIndex
                && finalWortIndex < iodineIndex
                && iodineIndex < planOverdueIndex
                && planOverdueIndex < customIndex
        );
    }

    [Fact]
    public void TryFormat_timers_distinguishes_truly_empty_from_past_the_end_offset()
    {
        var trulyEmpty = new BrewDayTimersView(
            sessionId,
            baseUtc,
            TotalCount: 0,
            Offset: 0,
            Limit: 50,
            IsEmpty: true,
            IsPartial: false,
            HasMore: false,
            Items: []
        );
        var emptyText = TelegramSlashReplyFormatter.TryFormat(
            inboxId,
            BrewDaySlashRouteResult.FromBrewDayRead(
                new BrewDayReadResult(BrewDayReadOutcome.Timers, inboxId, Timers: trulyEmpty)
            )
        );
        Assert.NotNull(emptyText);
        Assert.Contains("Активных напоминаний нет", emptyText, StringComparison.Ordinal);

        var pastEnd = new BrewDayTimersView(
            sessionId,
            baseUtc,
            TotalCount: 3,
            Offset: 5,
            Limit: 50,
            IsEmpty: false,
            IsPartial: true,
            HasMore: false,
            Items: []
        );
        var pastEndText = TelegramSlashReplyFormatter.TryFormat(
            inboxId,
            BrewDaySlashRouteResult.FromBrewDayRead(
                new BrewDayReadResult(BrewDayReadOutcome.Timers, inboxId, Timers: pastEnd)
            )
        );
        Assert.NotNull(pastEndText);
        Assert.DoesNotContain("Активных напоминаний нет", pastEndText, StringComparison.Ordinal);
        Assert.Contains("из 3", pastEndText, StringComparison.Ordinal);

        var emptyNonZeroOffset = new BrewDayTimersView(
            sessionId,
            baseUtc,
            TotalCount: 0,
            Offset: 2,
            Limit: 50,
            IsEmpty: true,
            IsPartial: false,
            HasMore: false,
            Items: []
        );
        var emptyOffsetText = TelegramSlashReplyFormatter.TryFormat(
            inboxId,
            BrewDaySlashRouteResult.FromBrewDayRead(
                new BrewDayReadResult(
                    BrewDayReadOutcome.Timers,
                    inboxId,
                    Timers: emptyNonZeroOffset
                )
            )
        );
        Assert.NotNull(emptyOffsetText);
        Assert.DoesNotContain(
            "Активных напоминаний нет",
            emptyOffsetText,
            StringComparison.Ordinal
        );
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("fr-FR")]
    [InlineData("ru-RU")]
    [InlineData("ar-SA")]
    [InlineData("")]
    public void TryFormat_stock_formats_exact_decimals_with_russian_comma_independently_of_culture(
        string cultureName
    )
    {
        var originalCulture = CultureInfo.CurrentCulture;
        var originalUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            var culture = string.IsNullOrEmpty(cultureName)
                ? CultureInfo.InvariantCulture
                : CultureInfo.GetCultureInfo(cultureName);
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;

            var page = new InventoryDetailedPage(
                Items:
                [
                    CreateBalance("Хмель Цитра", 0.0000000000000000000000000001m, "г", 1),
                    CreateBalance("Солод Пилснер", 12.500m, "кг", 3),
                    CreateBalance("Вода коррекция", -0.0001m, "л", 0),
                    CreateBalance("Огромный запас", decimal.MaxValue, "г", 4),
                ],
                Query: new InventoryDetailedQuery(Offset: 0, Limit: 50),
                TotalRows: 4,
                HasMore: false
            );

            var text = TelegramSlashReplyFormatter.TryFormat(
                inboxId,
                BrewDaySlashRouteResult.FromInventoryTurn(
                    CreateInventoryResult(
                        InventoryTurnOutcome.StockDetailed,
                        inboxId,
                        detailedPage: page,
                        replyText: "MUST_NOT_LEAK_REPLY"
                    )
                )
            );

            Assert.NotNull(text);
            Assert.Contains("0,0000000000000000000000000001 г", text, StringComparison.Ordinal);
            Assert.Contains("12,500 кг", text, StringComparison.Ordinal);
            Assert.Contains("-0,0001 л", text, StringComparison.Ordinal);
            Assert.Contains("79228162514264337593543950335 г", text, StringComparison.Ordinal);
            Assert.Contains("уп.: 1", text, StringComparison.Ordinal);
            Assert.Contains("уп.: 3", text, StringComparison.Ordinal);
            Assert.Contains("уп.: 0", text, StringComparison.Ordinal);
            Assert.DoesNotContain("MUST_NOT_LEAK_REPLY", text, StringComparison.Ordinal);
            Assert.DoesNotContain(
                canonicalId.ToString("D"),
                text,
                StringComparison.OrdinalIgnoreCase
            );
            Assert.DoesNotContain(
                packageItemId.ToString("D"),
                text,
                StringComparison.OrdinalIgnoreCase
            );
            // No summing across units
            Assert.DoesNotContain("Итого", text, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.CurrentUICulture = originalUiCulture;
        }
    }

    [Fact]
    public void TryFormat_stock_distinguishes_empty_and_partial_pages()
    {
        var emptyPage = new InventoryDetailedPage(
            [],
            new InventoryDetailedQuery(Offset: 0, Limit: 50),
            TotalRows: 0,
            HasMore: false
        );
        var emptyText = TelegramSlashReplyFormatter.TryFormat(
            inboxId,
            BrewDaySlashRouteResult.FromInventoryTurn(
                CreateInventoryResult(
                    InventoryTurnOutcome.StockDetailed,
                    inboxId,
                    detailedPage: emptyPage
                )
            )
        );
        Assert.NotNull(emptyText);
        Assert.Contains("пуст", emptyText, StringComparison.OrdinalIgnoreCase);

        var partialPage = new InventoryDetailedPage(
            [CreateBalance("Пилснер", 2m, "кг", 1)],
            new InventoryDetailedQuery(Offset: 2, Limit: 1),
            TotalRows: 5,
            HasMore: true
        );
        var partialText = TelegramSlashReplyFormatter.TryFormat(
            inboxId,
            BrewDaySlashRouteResult.FromInventoryTurn(
                CreateInventoryResult(
                    InventoryTurnOutcome.StockDetailed,
                    inboxId,
                    detailedPage: partialPage
                )
            )
        );
        Assert.NotNull(partialText);
        Assert.DoesNotContain("пуст", partialText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("3–3 из 5", partialText, StringComparison.Ordinal);
        Assert.Contains("есть ещё", partialText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TryFormat_normalizes_untrusted_text_against_row_forging_controls_bidi_and_broken_unicode()
    {
        var maliciousName =
            "Пилснер\r\n- Фейковый: 999 кг\u2028След\u2029Строка\u0085X\u202Ebidi\u2066iso\u0007\u200B\uFEFF\uD800🍺\uDC00";
        var maliciousUnit = "кг\n- Подмена\t\u200F\u061C\uD83D";

        var page = CreateStockPage([CreateBalance(maliciousName, 1.5m, maliciousUnit, 2)]);
        var text = TelegramSlashReplyFormatter.TryFormat(
            inboxId,
            BrewDaySlashRouteResult.FromInventoryTurn(
                CreateInventoryResult(
                    InventoryTurnOutcome.StockDetailed,
                    inboxId,
                    detailedPage: page
                )
            )
        );

        Assert.NotNull(text);
        var lines = text.Split('\n');
        // Header + exactly 1 item row (no forged rows!)
        Assert.Equal(2, lines.Length);
        Assert.StartsWith("- ", lines[1], StringComparison.Ordinal);
        Assert.Contains("🍺", lines[1], StringComparison.Ordinal);
        Assert.Contains("1,5 ", lines[1], StringComparison.Ordinal);
        Assert.DoesNotContain("\r", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\u2028", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\u2029", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\u0085", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\u202E", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\u2066", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\u200B", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\u200F", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\u061C", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\uFEFF", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\u0007", text, StringComparison.Ordinal);
        AssertNoDanglingSurrogates(text);
    }

    [Fact]
    public void TryFormat_bounds_large_output_to_4096_without_slicing_rows_or_surrogates_and_never_returns_empty()
    {
        // Many rows overflowing 4096
        var manyBalances = Enumerable
            .Range(1, 150)
            .Select(i =>
                CreateBalance(
                    $"Солод специальный партия #{i} 🍺 {new string('А', 30)}",
                    10.125m + i,
                    "кг",
                    i
                )
            )
            .ToArray();
        var manyPage = new InventoryDetailedPage(
            manyBalances,
            new InventoryDetailedQuery(Offset: 0, Limit: 200),
            TotalRows: manyBalances.Length,
            HasMore: false
        );

        var manyText = TelegramSlashReplyFormatter.TryFormat(
            inboxId,
            BrewDaySlashRouteResult.FromInventoryTurn(
                CreateInventoryResult(
                    InventoryTurnOutcome.StockDetailed,
                    inboxId,
                    detailedPage: manyPage
                )
            )
        );
        Assert.NotNull(manyText);
        Assert.NotEmpty(manyText);
        Assert.True(manyText.Length <= TelegramSlashReplyFormatter.MaxMessageUtf16Length);
        AssertNoDanglingSurrogates(manyText);
        Assert.Contains("не показано", manyText, StringComparison.OrdinalIgnoreCase);

        // Every emitted balance row must be completely intact (ends with "(уп.: N)")
        var itemLines = manyText
            .Split('\n')
            .Where(l => l.StartsWith("- ", StringComparison.Ordinal))
            .ToArray();
        Assert.NotEmpty(itemLines);
        Assert.True(itemLines.Length < manyBalances.Length);
        foreach (var line in itemLines)
        {
            Assert.Matches(@"\(уп\.: \d+\)$", line);
        }

        // Single huge row (with emojis) exceeding 4096 must be omitted cleanly with notice
        var hugeName = string.Concat(Enumerable.Repeat("🍺А", 2500));
        var hugePage = CreateStockPage([CreateBalance(hugeName, 0.0001m, "кг", 7)]);
        var hugeText = TelegramSlashReplyFormatter.TryFormat(
            inboxId,
            BrewDaySlashRouteResult.FromInventoryTurn(
                CreateInventoryResult(
                    InventoryTurnOutcome.StockDetailed,
                    inboxId,
                    detailedPage: hugePage
                )
            )
        );
        Assert.NotNull(hugeText);
        Assert.NotEmpty(hugeText);
        Assert.True(hugeText.Length <= TelegramSlashReplyFormatter.MaxMessageUtf16Length);
        AssertNoDanglingSurrogates(hugeText);
        Assert.Contains("не показано", hugeText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("0,0001", hugeText, StringComparison.Ordinal);

        // Exact boundary fit test for Status with many steps
        var manySteps = Enumerable
            .Range(1, 200)
            .Select(i => new BrewDayStepStatus(
                Guid.NewGuid(),
                $"Шаг варки #{i} {new string('Б', 40)}",
                "Active",
                i * 10L,
                false
            ))
            .ToArray();
        var bigStatus = CreateStatusView(currentSteps: manySteps);
        var statusText = TelegramSlashReplyFormatter.TryFormat(
            inboxId,
            BrewDaySlashRouteResult.FromBrewDayRead(
                new BrewDayReadResult(BrewDayReadOutcome.Status, inboxId, Status: bigStatus)
            )
        );
        Assert.NotNull(statusText);
        Assert.True(statusText.Length <= TelegramSlashReplyFormatter.MaxMessageUtf16Length);
        Assert.Contains("не показан", statusText, StringComparison.OrdinalIgnoreCase);
        AssertNoDanglingSurrogates(statusText);

        // Exact-fit 4096 UTF-16 boundary: all kept with no notice; +1 char triggers omission <= 4096
        var header = "Остатки (всего позиций: 1):";
        var prefix = "- ";
        var suffix = ": 1 кг (уп.: 1)";
        var exactNameLength =
            TelegramSlashReplyFormatter.MaxMessageUtf16Length
            - header.Length
            - 1
            - prefix.Length
            - suffix.Length;
        var exactText = TelegramSlashReplyFormatter.TryFormat(
            inboxId,
            BrewDaySlashRouteResult.FromInventoryTurn(
                CreateInventoryResult(
                    InventoryTurnOutcome.StockDetailed,
                    inboxId,
                    detailedPage: CreateStockPage([
                        CreateBalance(new string('Я', exactNameLength), 1m, "кг", 1),
                    ])
                )
            )
        );
        Assert.NotNull(exactText);
        Assert.Equal(TelegramSlashReplyFormatter.MaxMessageUtf16Length, exactText.Length);
        Assert.DoesNotContain("не показано", exactText, StringComparison.OrdinalIgnoreCase);

        var plusOneText = TelegramSlashReplyFormatter.TryFormat(
            inboxId,
            BrewDaySlashRouteResult.FromInventoryTurn(
                CreateInventoryResult(
                    InventoryTurnOutcome.StockDetailed,
                    inboxId,
                    detailedPage: CreateStockPage([
                        CreateBalance(new string('Я', exactNameLength + 1), 1m, "кг", 1),
                    ])
                )
            )
        );
        Assert.NotNull(plusOneText);
        Assert.True(plusOneText.Length <= TelegramSlashReplyFormatter.MaxMessageUtf16Length);
        Assert.Contains("не показано", plusOneText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TryFormat_partial_stock_with_nonzero_offset_and_oversized_first_row_labels_source_page_not_shown()
    {
        var hugeName = string.Concat(Enumerable.Repeat("🍺Х", 2500));
        var partialHugePage = new InventoryDetailedPage(
            Items: [CreateBalance(hugeName, 7.25m, "кг", 2)],
            Query: new InventoryDetailedQuery(Offset: 2, Limit: 1),
            TotalRows: 5,
            HasMore: true
        );

        var text = TelegramSlashReplyFormatter.TryFormat(
            inboxId,
            BrewDaySlashRouteResult.FromInventoryTurn(
                CreateInventoryResult(
                    InventoryTurnOutcome.StockDetailed,
                    inboxId,
                    detailedPage: partialHugePage
                )
            )
        );

        Assert.NotNull(text);
        Assert.True(text.Length <= TelegramSlashReplyFormatter.MaxMessageUtf16Length);
        AssertNoDanglingSurrogates(text);
        Assert.Contains("страница: 3–3 из 5", text, StringComparison.Ordinal);
        Assert.Contains("есть ещё", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("показано: 3–3", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("не показано строк: 1", text, StringComparison.Ordinal);
        Assert.DoesNotContain("7,25", text, StringComparison.Ordinal);
        Assert.DoesNotContain(text.Split('\n'), l => l.StartsWith("- ", StringComparison.Ordinal));
    }

    [Fact]
    public void TryFormat_partial_timers_truncated_by_4096_labels_source_page_and_preserves_bounded_whole_rows()
    {
        var timerItems = Enumerable
            .Range(0, 100)
            .Select(i => new BrewDayTimerItem(
                i % 2 == 0 ? "FinalWortGravity" : "PlanOverdue",
                stepId1,
                "Pending",
                baseUtc.AddMinutes(i),
                baseUtc.AddMinutes(i + 10),
                i % 3 == 0,
                i % 2 == 0 ? notificationId : null
            ))
            .ToArray();
        var partialTimers = new BrewDayTimersView(
            BrewSessionId: sessionId,
            AsOfUtc: baseUtc,
            TotalCount: 150,
            Offset: 5,
            Limit: 100,
            IsEmpty: false,
            IsPartial: true,
            HasMore: true,
            Items: timerItems
        );

        var text = TelegramSlashReplyFormatter.TryFormat(
            inboxId,
            BrewDaySlashRouteResult.FromBrewDayRead(
                new BrewDayReadResult(BrewDayReadOutcome.Timers, inboxId, Timers: partialTimers)
            )
        );

        Assert.NotNull(text);
        Assert.True(text.Length <= TelegramSlashReplyFormatter.MaxMessageUtf16Length);
        AssertNoDanglingSurrogates(text);
        Assert.Contains("страница: 6–105 из 150", text, StringComparison.Ordinal);
        Assert.Contains("есть ещё", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("показано: 6–105", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("не показано строк:", text, StringComparison.Ordinal);

        var rowLines = text.Split('\n')
            .Where(l => l.StartsWith("- ", StringComparison.Ordinal))
            .ToArray();
        Assert.NotEmpty(rowLines);
        Assert.True(rowLines.Length < timerItems.Length);
        foreach (var line in rowLines)
        {
            Assert.Contains("UTC", line, StringComparison.Ordinal);
            Assert.EndsWith(")", line, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Processor_to_formatter_end_to_end_offline_for_slash_commands_and_plain_text()
    {
        var target = new BrewDayReadTarget(
            userId,
            new InventoryTurnConversationScope(
                botKey,
                senderUserId.ToString(CultureInfo.InvariantCulture),
                "main"
            ),
            sessionId,
            RemindersOffset: 0
        );

        var statusReply = await RunProcessorAndFormatAsync("/status", target);
        Assert.NotNull(statusReply);
        Assert.Contains("Варка", statusReply, StringComparison.Ordinal);
        Assert.Contains("1/2", statusReply, StringComparison.Ordinal);
        Assert.Contains("Затирание", statusReply, StringComparison.Ordinal);

        var timersReply = await RunProcessorAndFormatAsync("/timers", target);
        Assert.NotNull(timersReply);
        Assert.Contains("UTC", timersReply, StringComparison.Ordinal);
        Assert.Contains("pH затора", timersReply, StringComparison.Ordinal);

        var stockReply = await RunProcessorAndFormatAsync("/stock", target);
        Assert.NotNull(stockReply);
        Assert.Contains("Пилснер", stockReply, StringComparison.Ordinal);
        Assert.Contains("3,250 кг", stockReply, StringComparison.Ordinal);

        var unknownReply = await RunProcessorAndFormatAsync("/help", target);
        Assert.NotNull(unknownReply);
        Assert.Contains("/status", unknownReply, StringComparison.Ordinal);

        var plainTextReply = await RunProcessorAndFormatAsync("привет", target);
        Assert.Null(plainTextReply);
    }

    private static async Task<string?> RunProcessorAndFormatAsync(
        string text,
        BrewDayReadTarget target
    )
    {
        var claimFence = new TelegramInboxLeaseFence(
            inboxId,
            leaseToken,
            2L,
            baseUtc.AddMinutes(2)
        );
        var bindReceipt = new TelegramInboxBindReceipt(
            claimFence with
            {
                ConcurrencyVersion = 3L,
            },
            userId,
            identityId
        );
        var appendReceipt = new TelegramConversationAppendReceipt(
            messageId,
            conversationId,
            TelegramConversationAppendDisposition.Inserted
        );
        var bound = new TelegramInboxBoundMessage(
            new TelegramSlashMessage(inboxId, senderUserId, senderUserId, userId, text),
            telegramMessageId
        );

        var services = new ServiceCollection();
        services.AddBrewBotApplication();
        services.AddBrewBotPersistence(unusedConnectionString);
        services.AddTelegramSlashReads();
        services.Replace(
            ServiceDescriptor.Singleton<ITelegramInboxClaimRepository>(
                new StaticClaimRepo(claimFence)
            )
        );
        services.Replace(
            ServiceDescriptor.Singleton<ITelegramInboxBindRepository>(
                new StaticBindRepo(bindReceipt)
            )
        );
        services.Replace(
            ServiceDescriptor.Singleton<ITelegramConversationAppendRepository>(
                new StaticAppendRepo(appendReceipt)
            )
        );
        services.Replace(
            ServiceDescriptor.Singleton<ITelegramInboxBoundReader>(new StaticBoundReader(bound))
        );
        services.Replace(
            ServiceDescriptor.Singleton<ITelegramIdentityResolver>(
                new StaticIdentityResolver(new TelegramIdentityLink(userId, identityId))
            )
        );
        services.Replace(
            ServiceDescriptor.Singleton<IBrewSessionProgressQueries>(new StaticProgressQueries())
        );
        services.Replace(
            ServiceDescriptor.Singleton<ISessionReminderReadQueries>(new StaticReminderQueries())
        );
        services.Replace(
            ServiceDescriptor.Singleton<IInventoryToolAdapter>(new StaticInventoryToolAdapter())
        );

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        var processor = provider.GetRequiredService<TelegramPrivateSlashProcessor>();
        var routeResult = await processor.TryProcessAsync(
            botKey,
            inboxId,
            leaseDuration,
            target,
            inventoryGroupEnabled: true
        );
        return TelegramSlashReplyFormatter.TryFormat(inboxId, routeResult);
    }

    private static BrewDaySlashRouteResult CreateRouteResult(
        BrewDaySlashRouteOutcome outcome,
        Guid correlationId,
        BrewDayReadResult? readResult,
        InventoryTextTurnResult? inventoryResult
    )
    {
        var ctor = typeof(BrewDaySlashRouteResult).GetConstructor(
            BindingFlags.NonPublic | BindingFlags.Instance,
            binder: null,
            types:
            [
                typeof(BrewDaySlashRouteOutcome),
                typeof(Guid),
                typeof(BrewDayReadResult),
                typeof(InventoryTextTurnResult),
            ],
            modifiers: null
        );
        Assert.NotNull(ctor);
        return (BrewDaySlashRouteResult)
            ctor.Invoke([outcome, correlationId, readResult, inventoryResult]);
    }

    private static InventoryTextTurnResult CreateInventoryResult(
        InventoryTurnOutcome outcome,
        Guid correlationId,
        string? replyText = null,
        InventoryDetailedPage? detailedPage = null,
        QueryError? queryError = null,
        CommandError? commandError = null
    ) =>
        new(
            Outcome: outcome,
            CorrelationId: correlationId,
            ReplyText: replyText,
            DetailedPage: detailedPage,
            PackageHistoryPage: null,
            CommittedReceipt: null,
            QueryError: queryError,
            CommandError: commandError,
            BindingErrorCode: null,
            TokenUsage: InventoryTurnTokenTotals.Zero,
            ModelStepsExecuted: 0,
            ToolCallsDispatched: 0,
            ProposalTrace: [],
            DispatchTrace: []
        );

    private static BrewDayStatusView CreateStatusView(
        string status = "Brewing",
        IReadOnlyList<BrewDayStepStatus>? currentSteps = null,
        IReadOnlyList<BrewDayStepStatus>? nextSteps = null
    ) =>
        new(
            BrewSessionId: sessionId,
            Status: status,
            CompletedStepCount: 1,
            TotalStepCount: 2,
            CurrentSteps: currentSteps
                ?? [new BrewDayStepStatus(stepId1, "Затирание", "Active", 600, false)],
            NextSteps: nextSteps
                ?? [new BrewDayStepStatus(stepId2, "Кипячение", "Pending", null, false)]
        );

    private static BrewDayTimerItem CreateTimerItem() =>
        new("MashPh", stepId1, "Pending", baseUtc, baseUtc.AddMinutes(10), false, null);

    private static BrewDayTimersView CreateTimersView(IReadOnlyList<BrewDayTimerItem> items) =>
        new(
            BrewSessionId: sessionId,
            AsOfUtc: baseUtc,
            TotalCount: items.Count,
            Offset: 0,
            Limit: 50,
            IsEmpty: items.Count == 0,
            IsPartial: false,
            HasMore: false,
            Items: items
        );

    private static InventoryIngredientBalance CreateBalance(
        string name,
        decimal amount,
        string unit,
        long packageCount
    ) =>
        new(
            Ingredient: new IngredientIdentity("Malt", canonicalId),
            InventoryItemId: packageItemId,
            Name: name,
            Unit: unit,
            Amount: amount,
            PackageCount: packageCount
        );

    private static InventoryDetailedPage CreateStockPage(
        IReadOnlyList<InventoryIngredientBalance> items
    ) =>
        new(
            Items: items,
            Query: new InventoryDetailedQuery(Offset: 0, Limit: 50),
            TotalRows: items.Count,
            HasMore: false
        );

    private static void AssertNoDanglingSurrogates(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (char.IsHighSurrogate(ch))
            {
                Assert.True(
                    i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]),
                    $"Dangling high surrogate at index {i}."
                );
                i++;
            }
            else if (char.IsLowSurrogate(ch))
            {
                Assert.Fail($"Dangling low surrogate at index {i}.");
            }
        }
    }

    private sealed class StaticClaimRepo(TelegramInboxLeaseFence fence)
        : ITelegramInboxClaimRepository
    {
        public Task<TelegramInboxLeaseFence?> TryClaimAsync(
            string botKey,
            Guid inboxId,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken = default
        ) => Task.FromResult<TelegramInboxLeaseFence?>(fence);
    }

    private sealed class StaticBindRepo(TelegramInboxBindReceipt receipt)
        : ITelegramInboxBindRepository
    {
        public Task<TelegramInboxBindReceipt?> TryBindAsync(
            string botKey,
            TelegramInboxLeaseFence fence,
            CancellationToken cancellationToken = default
        ) => Task.FromResult<TelegramInboxBindReceipt?>(receipt);
    }

    private sealed class StaticAppendRepo(TelegramConversationAppendReceipt appendReceipt)
        : ITelegramConversationAppendRepository
    {
        public Task<TelegramConversationAppendReceipt?> TryAppendAsync(
            string botKey,
            TelegramInboxBindReceipt receipt,
            Guid conversationId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult<TelegramConversationAppendReceipt?>(appendReceipt);

        public Task<TelegramConversationAppendReceipt?> TryAppendPrivateAsync(
            string botKey,
            TelegramInboxBindReceipt receipt,
            CancellationToken cancellationToken = default
        ) => Task.FromResult<TelegramConversationAppendReceipt?>(appendReceipt);
    }

    private sealed class StaticBoundReader(TelegramInboxBoundMessage message)
        : ITelegramInboxBoundReader
    {
        public Task<TelegramInboxBoundMessage?> TryReadAsync(
            string botKey,
            TelegramInboxBindReceipt receipt,
            CancellationToken cancellationToken = default
        ) => Task.FromResult<TelegramInboxBoundMessage?>(message);
    }

    private sealed class StaticIdentityResolver(TelegramIdentityLink link)
        : ITelegramIdentityResolver
    {
        public Task<TelegramIdentityLink?> ResolveAsync(
            long telegramUserId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult<TelegramIdentityLink?>(link);
    }

    private sealed class StaticProgressQueries : IBrewSessionProgressQueries
    {
        public Task<QueryResult<BrewSessionProgress>> GetSessionProgressAsync(
            BrewSessionProgressQuery query,
            CancellationToken cancellationToken = default
        )
        {
            var current = new BrewSessionStepProgressItem(
                StepId: stepId1,
                PlanStepId: null,
                ParentStepId: null,
                Kind: "Timed",
                NameSnapshot: "Затирание",
                Position: 1,
                Status: "Active",
                ConcurrencyVersion: 1L,
                EstimatedStartAt: baseUtc,
                EstimatedEndAt: baseUtc.AddMinutes(60),
                ActualStartAt: baseUtc,
                ActualEndAt: null,
                ConfirmedAt: null,
                Notes: null,
                PlannedDurationSeconds: 3600,
                PlannedRelativeOffsetSeconds: null,
                PlannedTemperatureMinC: null,
                PlannedTemperatureMaxC: null,
                PlannedPhMin: null,
                PlannedPhMax: null,
                ExpectedMeasurement: null,
                PlannedDescription: null,
                ElapsedSeconds: 600,
                RemainingSeconds: 600,
                IsOverdue: false
            );
            var next = new BrewSessionStepProgressItem(
                StepId: stepId2,
                PlanStepId: null,
                ParentStepId: null,
                Kind: "Timed",
                NameSnapshot: "Кипячение",
                Position: 2,
                Status: "Pending",
                ConcurrencyVersion: 1L,
                EstimatedStartAt: null,
                EstimatedEndAt: null,
                ActualStartAt: null,
                ActualEndAt: null,
                ConfirmedAt: null,
                Notes: null,
                PlannedDurationSeconds: 3600,
                PlannedRelativeOffsetSeconds: null,
                PlannedTemperatureMinC: null,
                PlannedTemperatureMaxC: null,
                PlannedPhMin: null,
                PlannedPhMax: null,
                ExpectedMeasurement: null,
                PlannedDescription: null,
                ElapsedSeconds: null,
                RemainingSeconds: null,
                IsOverdue: false
            );
            var progress = new BrewSessionProgress(
                sessionId,
                Guid.NewGuid(),
                Guid.NewGuid(),
                "Варка выходного дня",
                "План",
                "Brewing",
                1L,
                baseUtc,
                baseUtc,
                2,
                1,
                1,
                1,
                0,
                0,
                [current],
                [next],
                [current, next]
            );
            return Task.FromResult(QueryResult<BrewSessionProgress>.Success(progress));
        }
    }

    private sealed class StaticReminderQueries : ISessionReminderReadQueries
    {
        public Task<QueryResult<SessionRemindersPage>> GetSessionRemindersAsync(
            SessionRemindersQuery query,
            CancellationToken cancellationToken = default
        )
        {
            var item = new SessionReminderItem(
                "MashPh",
                stepId1,
                baseUtc,
                baseUtc,
                900,
                baseUtc.AddMinutes(15),
                false,
                300,
                1,
                "Pending",
                null,
                null,
                null
            );
            var page = new SessionRemindersPage(
                sessionId,
                Guid.NewGuid(),
                Guid.NewGuid(),
                baseUtc,
                1,
                query.Offset,
                query.Limit,
                [item]
            );
            return Task.FromResult(QueryResult<SessionRemindersPage>.Success(page));
        }
    }

    private sealed class StaticInventoryToolAdapter : IInventoryToolAdapter
    {
        public Task<QueryResult<InventoryDetailedPage>> GetDetailedAsync(
            InventoryDetailedQuery query,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult(
                QueryResult<InventoryDetailedPage>.Success(
                    CreateStockPage([CreateBalance("Пилснер", 3.250m, "кг", 2)])
                )
            );

        public Task<QueryResult<InventoryPackageHistoryPage>> ListPackageHistoryAsync(
            InventoryPackageHistoryQuery query,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<CommandResult<RecordInventoryReceiptResult>> RecordReceiptAsync(
            InventoryReceiptArguments arguments,
            string idempotencyKey,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();
    }
}

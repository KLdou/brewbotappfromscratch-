using System.Globalization;
using System.Text;

namespace BrewBotApp.Application.Notifications;

public static class ReminderDispatchMessageBuilder
{
    public sealed record BuiltMessage(string DeliveryKind, string Body);

    public static BuiltMessage Build(
        ReminderReconciliationScope scope,
        ReminderRecovery.RecoveryGroup group,
        IReadOnlyDictionary<Guid, ResolvedReminderDue> dueByNotificationId
    )
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(dueByNotificationId);

        if (group.Items.Count == 0)
        {
            throw new ArgumentException(
                "Recovery group must contain at least one due item.",
                nameof(group)
            );
        }

        var isCatchUp = group.Items.Count > 1 || group.Items[0].Lateness > TimeSpan.Zero;
        var deliveryKind = isCatchUp
            ? ReminderDispatchDeliveryKinds.CatchUp
            : ReminderDispatchDeliveryKinds.Single;

        var allPlanOverdue = true;
        var lines = new List<string>(group.Items.Count);
        for (var i = 0; i < group.Items.Count; i++)
        {
            var item = group.Items[i];
            if (!dueByNotificationId.TryGetValue(item.NotificationId, out var due))
            {
                throw new ArgumentException(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Missing due metadata for notification '{item.NotificationId:D}'."
                    ),
                    nameof(dueByNotificationId)
                );
            }

            if (
                !string.Equals(due.Kind, ReminderSchedule.KindPlanOverdue, StringComparison.Ordinal)
            )
            {
                allPlanOverdue = false;
            }

            var action = DescribeAction(due.Kind);
            var lateness = FormatLateness(item.Lateness);
            lines.Add(
                string.Create(CultureInfo.InvariantCulture, $"{i + 1}. {action} ({lateness})")
            );
        }

        var scopeHeader = scope.BrewSessionId.HasValue
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"Сессия {scope.BrewSessionId.Value:D} (план {scope.BrewPlanId:D})"
            )
            : string.Create(CultureInfo.InvariantCulture, $"План {scope.BrewPlanId:D}");

        var sb = new StringBuilder();
        sb.Append(isCatchUp ? "Сводка напоминаний — " : "Напоминание — ");
        sb.AppendLine(scopeHeader);
        foreach (var line in lines)
        {
            sb.AppendLine(line);
        }

        sb.Append(
            allPlanOverdue && !scope.BrewSessionId.HasValue
                ? "Подтвердите перенос или отмену плана. Автоматических изменений не выполнено."
                : "Сообщите фактический прогресс по шагам. Автоматических завершений не выполнено."
        );

        return new BuiltMessage(deliveryKind, sb.ToString());
    }

    private static string DescribeAction(string kind) =>
        kind switch
        {
            ReminderSchedule.KindStepDue => "Проверить шаг варки",
            ReminderSchedule.KindMashPh => "Измерить pH затора",
            ReminderSchedule.KindWaterSalts => "Проверить внесение солей для воды",
            ReminderSchedule.KindBoilGravity => "Измерить плотность в начале кипячения",
            ReminderSchedule.KindFinalWortGravity => "Измерить конечную плотность сусла",
            ReminderSchedule.KindIodineTest => "Провести йодную пробу",
            ReminderSchedule.KindPlanOverdue =>
                "Просрочен запланированный старт варки: перенесите или отмените план",
            _ => "Проверить напоминание",
        };

    private static string FormatLateness(TimeSpan lateness)
    {
        if (lateness <= TimeSpan.Zero)
        {
            return "вовремя";
        }

        var totalSeconds = (long)Math.Floor(lateness.TotalSeconds);
        if (totalSeconds <= 0)
        {
            return "опоздание < 1 сек";
        }

        var hours = totalSeconds / 3600;
        var minutes = (totalSeconds % 3600) / 60;
        var seconds = totalSeconds % 60;

        if (hours > 0)
        {
            return minutes > 0
                ? string.Create(CultureInfo.InvariantCulture, $"опоздание {hours} ч {minutes} мин")
                : string.Create(CultureInfo.InvariantCulture, $"опоздание {hours} ч");
        }

        if (minutes > 0)
        {
            return seconds > 0
                ? string.Create(
                    CultureInfo.InvariantCulture,
                    $"опоздание {minutes} мин {seconds} сек"
                )
                : string.Create(CultureInfo.InvariantCulture, $"опоздание {minutes} мин");
        }

        return string.Create(CultureInfo.InvariantCulture, $"опоздание {seconds} сек");
    }
}

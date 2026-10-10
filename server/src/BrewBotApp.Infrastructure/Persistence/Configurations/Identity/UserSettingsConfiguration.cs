using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BrewBotApp.Infrastructure.Persistence.Configurations.Identity;

public sealed class UserSettingsRowConfiguration : IEntityTypeConfiguration<UserSettingsRow>
{
    public void Configure(EntityTypeBuilder<UserSettingsRow> builder)
    {
        builder.ToTable(
            "user_settings",
            "brew",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_user_settings_value_time_zone",
                    "btrim(time_zone) <> ''"
                );
                table.HasCheckConstraint(
                    "ck_user_settings_value_unit_system",
                    "unit_system IN ('Metric', 'Imperial')"
                );
                table.HasCheckConstraint(
                    "ck_user_settings_value_density_unit",
                    "density_unit IN ('Brix', 'SG')"
                );
                table.HasCheckConstraint(
                    "ck_user_settings_value_density_method",
                    "density_method IN ('Hydrometer', 'Refractometer')"
                );
                table.HasCheckConstraint(
                    "ck_user_settings_value_repeat_seconds",
                    "repeat_seconds >= 1"
                );
                table.HasCheckConstraint(
                    "ck_user_settings_value_concurrency_version",
                    "concurrency_version >= 1"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_user_settings");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).IsRequired();
        builder.Property(x => x.TimeZone).HasColumnName("time_zone").HasColumnOrder(2).IsRequired();
        builder
            .Property(x => x.Language)
            .HasColumnName("language")
            .HasColumnOrder(3)
            .HasMaxLength(16)
            .IsRequired()
            .HasDefaultValueSql("'ru'");
        builder
            .Property(x => x.UnitSystem)
            .HasColumnName("unit_system")
            .HasColumnOrder(4)
            .HasMaxLength(40)
            .IsRequired()
            .HasDefaultValueSql("'Metric'");
        builder
            .Property(x => x.DensityUnit)
            .HasColumnName("density_unit")
            .HasColumnOrder(5)
            .HasMaxLength(40)
            .IsRequired()
            .HasDefaultValueSql("'Brix'");
        builder
            .Property(x => x.DensityMethod)
            .HasColumnName("density_method")
            .HasColumnOrder(6)
            .HasMaxLength(40)
            .IsRequired(false);
        builder
            .Property(x => x.DefaultDensityDeviceId)
            .HasColumnName("default_density_device_id")
            .HasColumnOrder(7)
            .IsRequired(false);
        builder
            .Property(x => x.RemindersEnabled)
            .HasColumnName("reminders_enabled")
            .HasColumnOrder(8)
            .IsRequired()
            .HasDefaultValueSql("true")
            .HasSentinel(true);
        builder
            .Property(x => x.RepeatSeconds)
            .HasColumnName("repeat_seconds")
            .HasColumnOrder(9)
            .IsRequired()
            .HasDefaultValueSql("300");
        builder
            .Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnOrder(10)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnOrder(11)
            .HasColumnType("timestamp with time zone")
            .IsRequired()
            .HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder
            .Property(x => x.ConcurrencyVersion)
            .HasColumnName("concurrency_version")
            .HasColumnOrder(12)
            .IsRequired()
            .HasDefaultValueSql("1")
            .IsConcurrencyToken();
        builder
            .HasIndex(x => new { x.UserId, x.Id }, "uq_user_settings_owner")
            .IsUnique()
            .HasDatabaseName("uq_user_settings_owner");
        builder
            .HasIndex(x => x.UserId, "uq_user_settings_one_per_user")
            .IsUnique()
            .HasDatabaseName("uq_user_settings_one_per_user");
        builder
            .HasOne<AppUserRow>(x => x.AppUser)
            .WithOne(x => x.UserSettingsItem)
            .HasForeignKey<UserSettingsRow>("UserId")
            .HasPrincipalKey<AppUserRow>("Id")
            .HasConstraintName("fk_user_settings_user_id")
            .IsRequired(true)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<MeasurementDeviceRow>(x => x.MeasurementDevice)
            .WithMany(x => x.UserSettingsItems)
            .HasForeignKey("UserId", "DefaultDensityDeviceId")
            .HasPrincipalKey("UserId", "Id")
            .HasConstraintName("fk_user_settings_user_id_default_density_device_id")
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

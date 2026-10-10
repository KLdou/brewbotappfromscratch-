using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BrewBotApp.Infrastructure.Persistence.Migrations;

/// <summary>Frozen physical schema declarations, generated from the reviewed source catalog.</summary>
public partial class InitialFullSchema : Migration
{
    public const string PhysicalDdlSha256 =
        "d879f344513ef50a4de2ca9abf6f1931be53a9985d6ee66a35f4647a09018a5a";

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """"
CREATE SCHEMA "brew";
CREATE TABLE "brew"."app_user" (
    "id" uuid NOT NULL,
    "display_name" text,
    "is_admin" boolean DEFAULT false NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    "archived_at" timestamptz,
    CONSTRAINT "pk_app_user" PRIMARY KEY ("id"),
    CONSTRAINT "ck_app_user_value_display_name" CHECK (btrim(display_name) <> ''),
    CONSTRAINT "ck_app_user_value_concurrency_version" CHECK (concurrency_version >= 1)
);
CREATE TABLE "brew"."user_identity" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "provider" varchar(40) NOT NULL,
    "external_user_id" text NOT NULL,
    "telegram_chat_id" bigint,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    "archived_at" timestamptz,
    CONSTRAINT "pk_user_identity" PRIMARY KEY ("id"),
    CONSTRAINT "uq_user_identity_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_user_identity_provider_external" UNIQUE ("provider", "external_user_id"),
    CONSTRAINT "uq_user_identity_one_per_user" UNIQUE ("user_id"),
    CONSTRAINT "ck_user_identity_value_provider" CHECK (provider IN ('Telegram')),
    CONSTRAINT "ck_user_identity_value_external_user_id" CHECK (btrim(external_user_id) <> ''),
    CONSTRAINT "ck_user_identity_value_concurrency_version" CHECK (concurrency_version >= 1)
);
CREATE TABLE "brew"."telegram_access" (
    "id" uuid NOT NULL,
    "telegram_user_id" bigint NOT NULL,
    "allowed" boolean DEFAULT true NOT NULL,
    "changed_by_user_id" uuid,
    "note" text,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    CONSTRAINT "pk_telegram_access" PRIMARY KEY ("id"),
    CONSTRAINT "uq_telegram_access_external" UNIQUE ("telegram_user_id"),
    CONSTRAINT "ck_telegram_access_value_telegram_user_id" CHECK (telegram_user_id > 0),
    CONSTRAINT "ck_telegram_access_value_note" CHECK (btrim(note) <> ''),
    CONSTRAINT "ck_telegram_access_value_concurrency_version" CHECK (concurrency_version >= 1)
);
CREATE TABLE "brew"."api_session" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "token_digest" bytea NOT NULL,
    "permission" varchar(40) DEFAULT 'Viewer' NOT NULL,
    "expires_at" timestamptz NOT NULL,
    "revoked_at" timestamptz,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    CONSTRAINT "pk_api_session" PRIMARY KEY ("id"),
    CONSTRAINT "uq_api_session_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_api_session_token" UNIQUE ("token_digest"),
    CONSTRAINT "ck_api_session_value_token_digest" CHECK (octet_length(token_digest) = 32),
    CONSTRAINT "ck_api_session_value_permission" CHECK (permission IN ('Viewer')),
    CONSTRAINT "ck_api_session_value_concurrency_version" CHECK (concurrency_version >= 1),
    CONSTRAINT "ck_api_session_expires" CHECK (expires_at > created_at)
);
CREATE TABLE "brew"."user_settings" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "time_zone" text NOT NULL,
    "language" varchar(16) DEFAULT 'ru' NOT NULL,
    "unit_system" varchar(40) DEFAULT 'Metric' NOT NULL,
    "density_unit" varchar(40) DEFAULT 'Brix' NOT NULL,
    "density_method" varchar(40),
    "default_density_device_id" uuid,
    "reminders_enabled" boolean DEFAULT true NOT NULL,
    "repeat_seconds" integer DEFAULT 300 NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    CONSTRAINT "pk_user_settings" PRIMARY KEY ("id"),
    CONSTRAINT "uq_user_settings_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_user_settings_one_per_user" UNIQUE ("user_id"),
    CONSTRAINT "ck_user_settings_value_time_zone" CHECK (btrim(time_zone) <> ''),
    CONSTRAINT "ck_user_settings_value_unit_system" CHECK (unit_system IN ('Metric', 'Imperial')),
    CONSTRAINT "ck_user_settings_value_density_unit" CHECK (density_unit IN ('Brix', 'SG')),
    CONSTRAINT "ck_user_settings_value_density_method" CHECK (density_method IN ('Hydrometer', 'Refractometer')),
    CONSTRAINT "ck_user_settings_value_repeat_seconds" CHECK (repeat_seconds >= 1),
    CONSTRAINT "ck_user_settings_value_concurrency_version" CHECK (concurrency_version >= 1)
);
CREATE TABLE "brew"."domain_operation" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "kind" text NOT NULL,
    "idempotency_key" text NOT NULL,
    "request_hash" char(64) NOT NULL,
    "status" varchar(40) NOT NULL,
    "source_message_id" uuid,
    "target_plan_id" uuid,
    "target_session_id" uuid,
    "candidate_recipe_version_id" uuid,
    "candidate_measurement_revision_id" uuid,
    "candidate_usage_revision_id" uuid,
    "expires_at" timestamptz,
    "committed_at" timestamptz,
    "confirmed_preview_hash" char(64),
    "confirmed_at" timestamptz,
    "confirmation_source_message_id" uuid,
    "confirmation_callback_digest" bytea,
    "error_code" text,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    CONSTRAINT "pk_domain_operation" PRIMARY KEY ("id"),
    CONSTRAINT "uq_domain_operation_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_domain_operation_idempotency" UNIQUE ("user_id", "idempotency_key"),
    CONSTRAINT "ck_domain_operation_value_kind" CHECK (btrim(kind) <> ''),
    CONSTRAINT "ck_domain_operation_value_idempotency_key" CHECK (btrim(idempotency_key) <> ''),
    CONSTRAINT "ck_domain_operation_value_request_hash" CHECK (request_hash ~ '^[0-9a-f]{64}$'),
    CONSTRAINT "ck_domain_operation_value_status" CHECK (status IN ('Prepared', 'AwaitingConfirmation', 'Committed', 'Rejected', 'Expired')),
    CONSTRAINT "ck_domain_operation_value_confirmed_preview_hash" CHECK (confirmed_preview_hash ~ '^[0-9a-f]{64}$'),
    CONSTRAINT "ck_domain_operation_value_confirmation_callback_digest" CHECK (octet_length(confirmation_callback_digest) = 32),
    CONSTRAINT "ck_domain_operation_value_error_code" CHECK (btrim(error_code) <> ''),
    CONSTRAINT "ck_domain_operation_value_concurrency_version" CHECK (concurrency_version >= 1),
    CONSTRAINT "ck_domain_operation_pending_expiry" CHECK (status <> 'AwaitingConfirmation' OR expires_at IS NOT NULL),
    CONSTRAINT "ck_domain_operation_commit_time" CHECK ((status = 'Committed') = (committed_at IS NOT NULL)),
    CONSTRAINT "ck_domain_operation_confirmation_evidence" CHECK ((confirmed_at IS NULL AND confirmed_preview_hash IS NULL AND confirmation_source_message_id IS NULL AND confirmation_callback_digest IS NULL) OR (confirmed_at IS NOT NULL AND confirmed_preview_hash IS NOT NULL AND num_nonnulls(confirmation_source_message_id, confirmation_callback_digest) = 1))
);
CREATE TABLE "brew"."operation_expectation" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "operation_id" uuid NOT NULL,
    "entity_kind" text NOT NULL,
    "entity_id" uuid NOT NULL,
    "expected_version" bigint NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_operation_expectation" PRIMARY KEY ("id"),
    CONSTRAINT "uq_operation_expectation_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_operation_expectation_target" UNIQUE ("user_id", "operation_id", "entity_kind", "entity_id"),
    CONSTRAINT "ck_operation_expectation_value_entity_kind" CHECK (btrim(entity_kind) <> ''),
    CONSTRAINT "ck_operation_expectation_value_expected_version" CHECK (expected_version >= 1)
);
CREATE TABLE "brew"."operation_stock_line" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "operation_id" uuid NOT NULL,
    "position" integer NOT NULL,
    "inventory_item_id" uuid NOT NULL,
    "amount_delta" numeric(18,6) NOT NULL,
    "existing_usage_id" uuid,
    "requested_actual_amount" numeric(18,6),
    "existing_transaction_id" uuid,
    "associate_amount" numeric(18,6),
    "ingredient_kind" varchar(40),
    "manufacturer_name" text,
    "country_of_origin" text,
    "form" text,
    "crop_year" integer,
    "alpha_acid_percent" numeric(18,6),
    "color_ebc" numeric(18,6),
    "extract_percent" numeric(18,6),
    "extract_basis" varchar(40),
    "moisture_percent" numeric(18,6),
    "concentration_percent" numeric(18,6),
    "concentration_basis" varchar(40),
    "density_g_per_ml" numeric(18,6),
    "grain_state" varchar(40),
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_operation_stock_line" PRIMARY KEY ("id"),
    CONSTRAINT "uq_operation_stock_line_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_operation_stock_line_line" UNIQUE ("user_id", "operation_id", "position"),
    CONSTRAINT "ck_operation_stock_line_value_position" CHECK (position >= 0),
    CONSTRAINT "ck_operation_stock_line_value_amount_delta" CHECK (amount_delta <> 'NaN'::numeric),
    CONSTRAINT "ck_operation_stock_line_value_requested_actual_amount" CHECK (requested_actual_amount <> 'NaN'::numeric AND requested_actual_amount >= 0),
    CONSTRAINT "ck_operation_stock_line_value_associate_amount" CHECK (associate_amount <> 'NaN'::numeric AND associate_amount >= 0),
    CONSTRAINT "ck_operation_stock_line_value_ingredient_kind" CHECK (ingredient_kind IN ('Malt', 'Hop', 'Yeast', 'WaterAddition', 'Adjunct', 'FiningOrProcessingAid', 'Other')),
    CONSTRAINT "ck_operation_stock_line_value_manufacturer_name" CHECK (btrim(manufacturer_name) <> ''),
    CONSTRAINT "ck_operation_stock_line_value_country_of_origin" CHECK (btrim(country_of_origin) <> ''),
    CONSTRAINT "ck_operation_stock_line_value_form" CHECK (btrim(form) <> ''),
    CONSTRAINT "ck_operation_stock_line_value_crop_year" CHECK (crop_year >= 1900),
    CONSTRAINT "ck_operation_stock_line_value_alpha_acid_percent" CHECK (alpha_acid_percent <> 'NaN'::numeric AND alpha_acid_percent >= 0 AND alpha_acid_percent <= 100),
    CONSTRAINT "ck_operation_stock_line_value_color_ebc" CHECK (color_ebc <> 'NaN'::numeric AND color_ebc >= 0),
    CONSTRAINT "ck_operation_stock_line_value_extract_percent" CHECK (extract_percent <> 'NaN'::numeric AND extract_percent >= 0 AND extract_percent <= 100),
    CONSTRAINT "ck_operation_stock_line_value_extract_basis" CHECK (extract_basis IN ('AsIs', 'DryBasis', 'Unknown')),
    CONSTRAINT "ck_operation_stock_line_value_moisture_percent" CHECK (moisture_percent <> 'NaN'::numeric AND moisture_percent >= 0 AND moisture_percent <= 100),
    CONSTRAINT "ck_operation_stock_line_value_concentration_percent" CHECK (concentration_percent <> 'NaN'::numeric AND concentration_percent >= 0 AND concentration_percent <= 100),
    CONSTRAINT "ck_operation_stock_line_value_concentration_basis" CHECK (concentration_basis IN ('MassFraction', 'VolumeFraction', 'Unknown')),
    CONSTRAINT "ck_operation_stock_line_value_density_g_per_ml" CHECK (density_g_per_ml <> 'NaN'::numeric AND density_g_per_ml >= 0),
    CONSTRAINT "ck_operation_stock_line_value_grain_state" CHECK (grain_state IN ('Whole', 'Milled')),
    CONSTRAINT "ck_operation_stock_line_density_positive" CHECK (density_g_per_ml IS NULL OR density_g_per_ml > 0),
    CONSTRAINT "ck_operation_stock_line_extract_basis" CHECK (extract_percent IS NULL OR extract_basis IS NOT NULL),
    CONSTRAINT "ck_operation_stock_line_concentration_basis" CHECK (concentration_percent IS NULL OR concentration_basis IS NOT NULL)
);
CREATE TABLE "brew"."operation_plan_impact" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "operation_id" uuid NOT NULL,
    "reservation_id" uuid NOT NULL,
    "reserved_reduction" numeric(18,6) NOT NULL,
    "resulting_deficit" numeric(18,6) NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_operation_plan_impact" PRIMARY KEY ("id"),
    CONSTRAINT "uq_operation_plan_impact_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_operation_plan_impact_reservation" UNIQUE ("user_id", "operation_id", "reservation_id"),
    CONSTRAINT "ck_operation_plan_impact_value_reserved_reduction" CHECK (reserved_reduction <> 'NaN'::numeric AND reserved_reduction >= 0),
    CONSTRAINT "ck_operation_plan_impact_value_resulting_deficit" CHECK (resulting_deficit <> 'NaN'::numeric AND resulting_deficit >= 0)
);
CREATE TABLE "brew"."domain_audit" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "operation_id" uuid NOT NULL,
    "entity_kind" text NOT NULL,
    "entity_id" uuid NOT NULL,
    "action" text NOT NULL,
    "details" jsonb,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_domain_audit" PRIMARY KEY ("id"),
    CONSTRAINT "uq_domain_audit_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "ck_domain_audit_value_entity_kind" CHECK (btrim(entity_kind) <> ''),
    CONSTRAINT "ck_domain_audit_value_action" CHECK (btrim(action) <> '')
);
CREATE TABLE "brew"."canonical_ingredient" (
    "id" uuid NOT NULL,
    "canonical_key" varchar(100) NOT NULL,
    "kind" varchar(40) NOT NULL,
    "parent_id" uuid,
    "name" text NOT NULL,
    "aliases" text[] DEFAULT '{}'::text[] NOT NULL,
    "description" text,
    "is_active" boolean DEFAULT true NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    "default_stock_mode" varchar(40) DEFAULT 'Tracked' NOT NULL,
    CONSTRAINT "pk_canonical_ingredient" PRIMARY KEY ("id"),
    CONSTRAINT "uq_canonical_ingredient_key" UNIQUE ("canonical_key"),
    CONSTRAINT "ck_canonical_ingredient_value_canonical_key" CHECK (btrim(canonical_key) <> ''),
    CONSTRAINT "ck_canonical_ingredient_value_kind" CHECK (kind IN ('Malt', 'Hop', 'Yeast', 'WaterAddition', 'Adjunct', 'FiningOrProcessingAid', 'Other')),
    CONSTRAINT "ck_canonical_ingredient_value_name" CHECK (btrim(name) <> ''),
    CONSTRAINT "ck_canonical_ingredient_value_description" CHECK (btrim(description) <> ''),
    CONSTRAINT "ck_canonical_ingredient_value_concurrency_version" CHECK (concurrency_version >= 1),
    CONSTRAINT "ck_canonical_ingredient_stock_mode" CHECK (default_stock_mode IN ('Tracked', 'AssumedAvailable')),
    CONSTRAINT "ck_canonical_ingredient_not_self" CHECK (parent_id IS NULL OR parent_id <> id)
);
CREATE TABLE "brew"."ingredient_tag" (
    "id" uuid NOT NULL,
    "key" varchar(100) NOT NULL,
    "name" text NOT NULL,
    "category" text,
    "description" text,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    CONSTRAINT "pk_ingredient_tag" PRIMARY KEY ("id"),
    CONSTRAINT "uq_ingredient_tag_key" UNIQUE ("key"),
    CONSTRAINT "ck_ingredient_tag_value_key" CHECK (btrim(key) <> ''),
    CONSTRAINT "ck_ingredient_tag_value_name" CHECK (btrim(name) <> ''),
    CONSTRAINT "ck_ingredient_tag_value_category" CHECK (btrim(category) <> ''),
    CONSTRAINT "ck_ingredient_tag_value_description" CHECK (btrim(description) <> ''),
    CONSTRAINT "ck_ingredient_tag_value_concurrency_version" CHECK (concurrency_version >= 1)
);
CREATE TABLE "brew"."canonical_ingredient_tag" (
    "canonical_ingredient_id" uuid NOT NULL,
    "tag_id" uuid NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_canonical_ingredient_tag" PRIMARY KEY ("canonical_ingredient_id", "tag_id")
);
CREATE TABLE "brew"."beer_style" (
    "id" uuid NOT NULL,
    "standard" text NOT NULL,
    "standard_version" text NOT NULL,
    "dataset_revision" text NOT NULL,
    "code" text NOT NULL,
    "name" text NOT NULL,
    "description" text,
    "og_brix_min" numeric(18,6),
    "og_brix_max" numeric(18,6),
    "fg_brix_min" numeric(18,6),
    "fg_brix_max" numeric(18,6),
    "abv_percent_min" numeric(18,6),
    "abv_percent_max" numeric(18,6),
    "ibu_min" numeric(18,6),
    "ibu_max" numeric(18,6),
    "color_ebc_min" numeric(18,6),
    "color_ebc_max" numeric(18,6),
    "ca_min_ppm" numeric(18,6),
    "ca_max_ppm" numeric(18,6),
    "mg_min_ppm" numeric(18,6),
    "mg_max_ppm" numeric(18,6),
    "na_min_ppm" numeric(18,6),
    "na_max_ppm" numeric(18,6),
    "cl_min_ppm" numeric(18,6),
    "cl_max_ppm" numeric(18,6),
    "so4_min_ppm" numeric(18,6),
    "so4_max_ppm" numeric(18,6),
    "hco3_min_ppm" numeric(18,6),
    "hco3_max_ppm" numeric(18,6),
    "chloride_sulfate_preference" varchar(40),
    "source_document_version_id" uuid,
    "is_active" boolean DEFAULT true NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_beer_style" PRIMARY KEY ("id"),
    CONSTRAINT "uq_beer_style_standard_code" UNIQUE ("standard", "standard_version", "dataset_revision", "code"),
    CONSTRAINT "ck_beer_style_value_standard" CHECK (btrim(standard) <> ''),
    CONSTRAINT "ck_beer_style_value_standard_version" CHECK (btrim(standard_version) <> ''),
    CONSTRAINT "ck_beer_style_value_dataset_revision" CHECK (btrim(dataset_revision) <> ''),
    CONSTRAINT "ck_beer_style_value_code" CHECK (btrim(code) <> ''),
    CONSTRAINT "ck_beer_style_value_name" CHECK (btrim(name) <> ''),
    CONSTRAINT "ck_beer_style_value_description" CHECK (btrim(description) <> ''),
    CONSTRAINT "ck_beer_style_value_og_brix_min" CHECK (og_brix_min <> 'NaN'::numeric AND og_brix_min >= 0 AND og_brix_min <= 100),
    CONSTRAINT "ck_beer_style_value_og_brix_max" CHECK (og_brix_max <> 'NaN'::numeric AND og_brix_max >= 0 AND og_brix_max <= 100),
    CONSTRAINT "ck_beer_style_value_fg_brix_min" CHECK (fg_brix_min <> 'NaN'::numeric AND fg_brix_min <= 100),
    CONSTRAINT "ck_beer_style_value_fg_brix_max" CHECK (fg_brix_max <> 'NaN'::numeric AND fg_brix_max <= 100),
    CONSTRAINT "ck_beer_style_value_abv_percent_min" CHECK (abv_percent_min <> 'NaN'::numeric AND abv_percent_min >= 0 AND abv_percent_min <= 100),
    CONSTRAINT "ck_beer_style_value_abv_percent_max" CHECK (abv_percent_max <> 'NaN'::numeric AND abv_percent_max >= 0 AND abv_percent_max <= 100),
    CONSTRAINT "ck_beer_style_value_ibu_min" CHECK (ibu_min <> 'NaN'::numeric AND ibu_min >= 0),
    CONSTRAINT "ck_beer_style_value_ibu_max" CHECK (ibu_max <> 'NaN'::numeric AND ibu_max >= 0),
    CONSTRAINT "ck_beer_style_value_color_ebc_min" CHECK (color_ebc_min <> 'NaN'::numeric AND color_ebc_min >= 0),
    CONSTRAINT "ck_beer_style_value_color_ebc_max" CHECK (color_ebc_max <> 'NaN'::numeric AND color_ebc_max >= 0),
    CONSTRAINT "ck_beer_style_value_ca_min_ppm" CHECK (ca_min_ppm <> 'NaN'::numeric AND ca_min_ppm >= 0),
    CONSTRAINT "ck_beer_style_value_ca_max_ppm" CHECK (ca_max_ppm <> 'NaN'::numeric AND ca_max_ppm >= 0),
    CONSTRAINT "ck_beer_style_value_mg_min_ppm" CHECK (mg_min_ppm <> 'NaN'::numeric AND mg_min_ppm >= 0),
    CONSTRAINT "ck_beer_style_value_mg_max_ppm" CHECK (mg_max_ppm <> 'NaN'::numeric AND mg_max_ppm >= 0),
    CONSTRAINT "ck_beer_style_value_na_min_ppm" CHECK (na_min_ppm <> 'NaN'::numeric AND na_min_ppm >= 0),
    CONSTRAINT "ck_beer_style_value_na_max_ppm" CHECK (na_max_ppm <> 'NaN'::numeric AND na_max_ppm >= 0),
    CONSTRAINT "ck_beer_style_value_cl_min_ppm" CHECK (cl_min_ppm <> 'NaN'::numeric AND cl_min_ppm >= 0),
    CONSTRAINT "ck_beer_style_value_cl_max_ppm" CHECK (cl_max_ppm <> 'NaN'::numeric AND cl_max_ppm >= 0),
    CONSTRAINT "ck_beer_style_value_so4_min_ppm" CHECK (so4_min_ppm <> 'NaN'::numeric AND so4_min_ppm >= 0),
    CONSTRAINT "ck_beer_style_value_so4_max_ppm" CHECK (so4_max_ppm <> 'NaN'::numeric AND so4_max_ppm >= 0),
    CONSTRAINT "ck_beer_style_value_hco3_min_ppm" CHECK (hco3_min_ppm <> 'NaN'::numeric AND hco3_min_ppm >= 0),
    CONSTRAINT "ck_beer_style_value_hco3_max_ppm" CHECK (hco3_max_ppm <> 'NaN'::numeric AND hco3_max_ppm >= 0),
    CONSTRAINT "ck_beer_style_value_chloride_sulfate_preference" CHECK (chloride_sulfate_preference IN ('Malt', 'Balanced', 'Hop')),
    CONSTRAINT "ck_beer_style_og_brix_min_range" CHECK (og_brix_min IS NULL OR og_brix_max IS NULL OR og_brix_min <= og_brix_max),
    CONSTRAINT "ck_beer_style_fg_brix_min_range" CHECK (fg_brix_min IS NULL OR fg_brix_max IS NULL OR fg_brix_min <= fg_brix_max),
    CONSTRAINT "ck_beer_style_abv_percent_min_range" CHECK (abv_percent_min IS NULL OR abv_percent_max IS NULL OR abv_percent_min <= abv_percent_max),
    CONSTRAINT "ck_beer_style_ibu_min_range" CHECK (ibu_min IS NULL OR ibu_max IS NULL OR ibu_min <= ibu_max),
    CONSTRAINT "ck_beer_style_color_ebc_min_range" CHECK (color_ebc_min IS NULL OR color_ebc_max IS NULL OR color_ebc_min <= color_ebc_max),
    CONSTRAINT "ck_beer_style_ca_min_ppm_range" CHECK (ca_min_ppm IS NULL OR ca_max_ppm IS NULL OR ca_min_ppm <= ca_max_ppm),
    CONSTRAINT "ck_beer_style_mg_min_ppm_range" CHECK (mg_min_ppm IS NULL OR mg_max_ppm IS NULL OR mg_min_ppm <= mg_max_ppm),
    CONSTRAINT "ck_beer_style_na_min_ppm_range" CHECK (na_min_ppm IS NULL OR na_max_ppm IS NULL OR na_min_ppm <= na_max_ppm),
    CONSTRAINT "ck_beer_style_cl_min_ppm_range" CHECK (cl_min_ppm IS NULL OR cl_max_ppm IS NULL OR cl_min_ppm <= cl_max_ppm),
    CONSTRAINT "ck_beer_style_so4_min_ppm_range" CHECK (so4_min_ppm IS NULL OR so4_max_ppm IS NULL OR so4_min_ppm <= so4_max_ppm),
    CONSTRAINT "ck_beer_style_hco3_min_ppm_range" CHECK (hco3_min_ppm IS NULL OR hco3_max_ppm IS NULL OR hco3_min_ppm <= hco3_max_ppm)
);
CREATE TABLE "brew"."ingredient_reference" (
    "id" uuid NOT NULL,
    "canonical_ingredient_id" uuid NOT NULL,
    "revision_number" integer NOT NULL,
    "ingredient_kind" varchar(40),
    "manufacturer_name" text,
    "country_of_origin" text,
    "form" text,
    "crop_year" integer,
    "alpha_acid_percent" numeric(18,6),
    "color_ebc" numeric(18,6),
    "extract_percent" numeric(18,6),
    "extract_basis" varchar(40),
    "moisture_percent" numeric(18,6),
    "concentration_percent" numeric(18,6),
    "concentration_basis" varchar(40),
    "density_g_per_ml" numeric(18,6),
    "grain_state" varchar(40),
    "source_document_version_id" uuid NOT NULL,
    "source_locator" text,
    "effective_from" timestamptz NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_ingredient_reference" PRIMARY KEY ("id"),
    CONSTRAINT "uq_ingredient_reference_revision" UNIQUE ("canonical_ingredient_id", "revision_number"),
    CONSTRAINT "ck_ingredient_reference_value_revision_number" CHECK (revision_number >= 1),
    CONSTRAINT "ck_ingredient_reference_value_ingredient_kind" CHECK (ingredient_kind IN ('Malt', 'Hop', 'Yeast', 'WaterAddition', 'Adjunct', 'FiningOrProcessingAid', 'Other')),
    CONSTRAINT "ck_ingredient_reference_value_manufacturer_name" CHECK (btrim(manufacturer_name) <> ''),
    CONSTRAINT "ck_ingredient_reference_value_country_of_origin" CHECK (btrim(country_of_origin) <> ''),
    CONSTRAINT "ck_ingredient_reference_value_form" CHECK (btrim(form) <> ''),
    CONSTRAINT "ck_ingredient_reference_value_crop_year" CHECK (crop_year >= 1900),
    CONSTRAINT "ck_ingredient_reference_value_alpha_acid_percent" CHECK (alpha_acid_percent <> 'NaN'::numeric AND alpha_acid_percent >= 0 AND alpha_acid_percent <= 100),
    CONSTRAINT "ck_ingredient_reference_value_color_ebc" CHECK (color_ebc <> 'NaN'::numeric AND color_ebc >= 0),
    CONSTRAINT "ck_ingredient_reference_value_extract_percent" CHECK (extract_percent <> 'NaN'::numeric AND extract_percent >= 0 AND extract_percent <= 100),
    CONSTRAINT "ck_ingredient_reference_value_extract_basis" CHECK (extract_basis IN ('AsIs', 'DryBasis', 'Unknown')),
    CONSTRAINT "ck_ingredient_reference_value_moisture_percent" CHECK (moisture_percent <> 'NaN'::numeric AND moisture_percent >= 0 AND moisture_percent <= 100),
    CONSTRAINT "ck_ingredient_reference_value_concentration_percent" CHECK (concentration_percent <> 'NaN'::numeric AND concentration_percent >= 0 AND concentration_percent <= 100),
    CONSTRAINT "ck_ingredient_reference_value_concentration_basis" CHECK (concentration_basis IN ('MassFraction', 'VolumeFraction', 'Unknown')),
    CONSTRAINT "ck_ingredient_reference_value_density_g_per_ml" CHECK (density_g_per_ml <> 'NaN'::numeric AND density_g_per_ml >= 0),
    CONSTRAINT "ck_ingredient_reference_value_grain_state" CHECK (grain_state IN ('Whole', 'Milled')),
    CONSTRAINT "ck_ingredient_reference_value_source_locator" CHECK (btrim(source_locator) <> ''),
    CONSTRAINT "ck_ingredient_reference_density_positive" CHECK (density_g_per_ml IS NULL OR density_g_per_ml > 0),
    CONSTRAINT "ck_ingredient_reference_extract_basis" CHECK (extract_percent IS NULL OR extract_basis IS NOT NULL),
    CONSTRAINT "ck_ingredient_reference_concentration_basis" CHECK (concentration_percent IS NULL OR concentration_basis IS NOT NULL)
);
CREATE TABLE "brew"."calculation_policy" (
    "id" uuid NOT NULL,
    "key" text NOT NULL,
    "revision_number" integer NOT NULL,
    "initial_efficiency_percent" numeric(18,6) NOT NULL,
    "efficiency_basis" varchar(40) NOT NULL,
    "malt_absorption_ml_per_g" numeric(18,6),
    "source_document_version_id" uuid NOT NULL,
    "description" text NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_calculation_policy" PRIMARY KEY ("id"),
    CONSTRAINT "uq_calculation_policy_revision" UNIQUE ("key", "revision_number"),
    CONSTRAINT "ck_calculation_policy_value_key" CHECK (btrim(key) <> ''),
    CONSTRAINT "ck_calculation_policy_value_revision_number" CHECK (revision_number >= 1),
    CONSTRAINT "ck_calculation_policy_value_initial_efficiency_percent" CHECK (initial_efficiency_percent <> 'NaN'::numeric AND initial_efficiency_percent >= 0 AND initial_efficiency_percent <= 100),
    CONSTRAINT "ck_calculation_policy_value_efficiency_basis" CHECK (efficiency_basis IN ('MashExtraction', 'IntoFermenter')),
    CONSTRAINT "ck_calculation_policy_value_malt_absorption_ml_per_g" CHECK (malt_absorption_ml_per_g <> 'NaN'::numeric AND malt_absorption_ml_per_g >= 0),
    CONSTRAINT "ck_calculation_policy_value_description" CHECK (btrim(description) <> '')
);
CREATE TABLE "brew"."equipment" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "kind" varchar(40) NOT NULL,
    "name" text NOT NULL,
    "operational_status" varchar(40) DEFAULT 'Unknown' NOT NULL,
    "status_note" text,
    "capacity_ml" numeric(18,6),
    "working_min_ml" numeric(18,6),
    "working_recommended_ml" numeric(18,6),
    "working_max_ml" numeric(18,6),
    "fermentation_max_ml" numeric(18,6),
    "boil_off_ml_per_hour" numeric(18,6),
    "notes" text,
    "metadata" jsonb,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    "archived_at" timestamptz,
    CONSTRAINT "pk_equipment" PRIMARY KEY ("id"),
    CONSTRAINT "uq_equipment_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "ck_equipment_value_kind" CHECK (kind IN ('Kettle', 'Fermenter', 'Mill', 'Chiller', 'TemperatureController', 'MeasuringDevice', 'Other')),
    CONSTRAINT "ck_equipment_value_name" CHECK (btrim(name) <> ''),
    CONSTRAINT "ck_equipment_value_operational_status" CHECK (operational_status IN ('Unknown', 'Serviceable', 'Faulty', 'Maintenance')),
    CONSTRAINT "ck_equipment_value_status_note" CHECK (btrim(status_note) <> ''),
    CONSTRAINT "ck_equipment_value_capacity_ml" CHECK (capacity_ml <> 'NaN'::numeric AND capacity_ml >= 0),
    CONSTRAINT "ck_equipment_value_working_min_ml" CHECK (working_min_ml <> 'NaN'::numeric AND working_min_ml >= 0),
    CONSTRAINT "ck_equipment_value_working_recommended_ml" CHECK (working_recommended_ml <> 'NaN'::numeric AND working_recommended_ml >= 0),
    CONSTRAINT "ck_equipment_value_working_max_ml" CHECK (working_max_ml <> 'NaN'::numeric AND working_max_ml >= 0),
    CONSTRAINT "ck_equipment_value_fermentation_max_ml" CHECK (fermentation_max_ml <> 'NaN'::numeric AND fermentation_max_ml >= 0),
    CONSTRAINT "ck_equipment_value_boil_off_ml_per_hour" CHECK (boil_off_ml_per_hour <> 'NaN'::numeric AND boil_off_ml_per_hour >= 0),
    CONSTRAINT "ck_equipment_value_notes" CHECK (btrim(notes) <> ''),
    CONSTRAINT "ck_equipment_value_concurrency_version" CHECK (concurrency_version >= 1),
    CONSTRAINT "ck_equipment_working_min_ml_range" CHECK (working_min_ml IS NULL OR working_max_ml IS NULL OR working_min_ml <= working_max_ml)
);
CREATE TABLE "brew"."equipment_power" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "equipment_id" uuid NOT NULL,
    "watts" integer NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    "archived_at" timestamptz,
    CONSTRAINT "pk_equipment_power" PRIMARY KEY ("id"),
    CONSTRAINT "uq_equipment_power_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_equipment_power_watts" UNIQUE ("user_id", "equipment_id", "watts"),
    CONSTRAINT "uq_equipment_power_anchor_user_id_equipment_id_id" UNIQUE ("user_id", "equipment_id", "id"),
    CONSTRAINT "ck_equipment_power_value_watts" CHECK (watts >= 1),
    CONSTRAINT "ck_equipment_power_value_concurrency_version" CHECK (concurrency_version >= 1)
);
CREATE TABLE "brew"."equipment_performance" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "equipment_id" uuid NOT NULL,
    "power_id" uuid,
    "heating_c_per_second" numeric(18,6),
    "boil_off_ml_per_hour" numeric(18,6),
    "sample_count" integer NOT NULL,
    "sample_from" timestamptz NOT NULL,
    "sample_to" timestamptz NOT NULL,
    "state" varchar(40) NOT NULL,
    "decision_operation_id" uuid,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    CONSTRAINT "pk_equipment_performance" PRIMARY KEY ("id"),
    CONSTRAINT "uq_equipment_performance_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "ck_equipment_performance_value_heating_c_per_second" CHECK (heating_c_per_second <> 'NaN'::numeric AND heating_c_per_second >= 0),
    CONSTRAINT "ck_equipment_performance_value_boil_off_ml_per_hour" CHECK (boil_off_ml_per_hour <> 'NaN'::numeric AND boil_off_ml_per_hour >= 0),
    CONSTRAINT "ck_equipment_performance_value_sample_count" CHECK (sample_count >= 1),
    CONSTRAINT "ck_equipment_performance_value_state" CHECK (state IN ('Suggested', 'Accepted', 'Dismissed')),
    CONSTRAINT "ck_equipment_performance_value_concurrency_version" CHECK (concurrency_version >= 1)
);
CREATE TABLE "brew"."measurement_device" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "equipment_id" uuid NOT NULL,
    "kind" varchar(40) NOT NULL,
    "raw_offset" numeric(18,6),
    "offset_unit" text,
    "calibration_temperature_c" numeric(18,6),
    "wort_correction_factor" numeric(18,6),
    "notes" text,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    "archived_at" timestamptz,
    CONSTRAINT "pk_measurement_device" PRIMARY KEY ("id"),
    CONSTRAINT "uq_measurement_device_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_measurement_device_equipment" UNIQUE ("user_id", "equipment_id"),
    CONSTRAINT "ck_measurement_device_value_kind" CHECK (kind IN ('Hydrometer', 'Refractometer', 'PhMeter', 'Thermometer', 'Other')),
    CONSTRAINT "ck_measurement_device_value_raw_offset" CHECK (raw_offset <> 'NaN'::numeric),
    CONSTRAINT "ck_measurement_device_value_offset_unit" CHECK (btrim(offset_unit) <> ''),
    CONSTRAINT "ck_measurement_device_value_calibration_temperature_c" CHECK (calibration_temperature_c <> 'NaN'::numeric AND calibration_temperature_c >= -273.15),
    CONSTRAINT "ck_measurement_device_value_wort_correction_factor" CHECK (wort_correction_factor <> 'NaN'::numeric AND wort_correction_factor >= 0),
    CONSTRAINT "ck_measurement_device_value_notes" CHECK (btrim(notes) <> ''),
    CONSTRAINT "ck_measurement_device_value_concurrency_version" CHECK (concurrency_version >= 1)
);
CREATE TABLE "brew"."water_profile" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "name" text NOT NULL,
    "ca_ppm" numeric(18,6),
    "mg_ppm" numeric(18,6),
    "na_ppm" numeric(18,6),
    "cl_ppm" numeric(18,6),
    "so4_ppm" numeric(18,6),
    "hco3_ppm" numeric(18,6),
    "ph" numeric(18,6),
    "source_document_version_id" uuid,
    "notes" text,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    "archived_at" timestamptz,
    CONSTRAINT "pk_water_profile" PRIMARY KEY ("id"),
    CONSTRAINT "uq_water_profile_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "ck_water_profile_value_name" CHECK (btrim(name) <> ''),
    CONSTRAINT "ck_water_profile_value_ca_ppm" CHECK (ca_ppm <> 'NaN'::numeric AND ca_ppm >= 0),
    CONSTRAINT "ck_water_profile_value_mg_ppm" CHECK (mg_ppm <> 'NaN'::numeric AND mg_ppm >= 0),
    CONSTRAINT "ck_water_profile_value_na_ppm" CHECK (na_ppm <> 'NaN'::numeric AND na_ppm >= 0),
    CONSTRAINT "ck_water_profile_value_cl_ppm" CHECK (cl_ppm <> 'NaN'::numeric AND cl_ppm >= 0),
    CONSTRAINT "ck_water_profile_value_so4_ppm" CHECK (so4_ppm <> 'NaN'::numeric AND so4_ppm >= 0),
    CONSTRAINT "ck_water_profile_value_hco3_ppm" CHECK (hco3_ppm <> 'NaN'::numeric AND hco3_ppm >= 0),
    CONSTRAINT "ck_water_profile_value_ph" CHECK (ph <> 'NaN'::numeric AND ph >= 0 AND ph <= 14),
    CONSTRAINT "ck_water_profile_value_notes" CHECK (btrim(notes) <> ''),
    CONSTRAINT "ck_water_profile_value_concurrency_version" CHECK (concurrency_version >= 1)
);
CREATE TABLE "brew"."recipe" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "name" text NOT NULL,
    "state" varchar(40) NOT NULL,
    "visibility" varchar(40) DEFAULT 'Private' NOT NULL,
    "current_version_id" uuid,
    "copied_from_recipe_id" uuid,
    "internal_notes" text,
    "public_notes" text,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    "archived_at" timestamptz,
    CONSTRAINT "pk_recipe" PRIMARY KEY ("id"),
    CONSTRAINT "uq_recipe_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "ck_recipe_value_name" CHECK (btrim(name) <> ''),
    CONSTRAINT "ck_recipe_value_state" CHECK (state IN ('Proposed', 'Saved')),
    CONSTRAINT "ck_recipe_value_visibility" CHECK (visibility IN ('Private', 'Unlisted', 'Public')),
    CONSTRAINT "ck_recipe_value_internal_notes" CHECK (btrim(internal_notes) <> ''),
    CONSTRAINT "ck_recipe_value_public_notes" CHECK (btrim(public_notes) <> ''),
    CONSTRAINT "ck_recipe_value_concurrency_version" CHECK (concurrency_version >= 1),
    CONSTRAINT "ck_recipe_saved_current" CHECK (state <> 'Saved' OR current_version_id IS NOT NULL)
);
CREATE TABLE "brew"."recipe_version" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "recipe_id" uuid NOT NULL,
    "revision_number" integer NOT NULL,
    "parent_version_id" uuid,
    "name_snapshot" text NOT NULL,
    "beer_style_id" uuid,
    "target_volume_ml" numeric(18,6),
    "target_volume_basis" varchar(40),
    "target_og_brix" numeric(18,6),
    "target_fg_brix" numeric(18,6),
    "target_abv_percent" numeric(18,6),
    "target_ibu" numeric(18,6),
    "target_color_ebc" numeric(18,6),
    "efficiency_percent" numeric(18,6),
    "efficiency_basis" varchar(40),
    "calculation_policy_id" uuid,
    "source_kind" text NOT NULL,
    "source_url" text,
    "source_name" text,
    "source_author" text,
    "source_format" text,
    "source_raw" jsonb,
    "proposal_operation_id" uuid NOT NULL,
    "accepted_at" timestamptz,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_recipe_version" PRIMARY KEY ("id"),
    CONSTRAINT "uq_recipe_version_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_recipe_version_revision" UNIQUE ("user_id", "recipe_id", "revision_number"),
    CONSTRAINT "uq_recipe_version_anchor_user_id_recipe_id_id" UNIQUE ("user_id", "recipe_id", "id"),
    CONSTRAINT "ck_recipe_version_value_revision_number" CHECK (revision_number >= 1),
    CONSTRAINT "ck_recipe_version_value_name_snapshot" CHECK (btrim(name_snapshot) <> ''),
    CONSTRAINT "ck_recipe_version_value_target_volume_ml" CHECK (target_volume_ml <> 'NaN'::numeric AND target_volume_ml >= 0),
    CONSTRAINT "ck_recipe_version_value_target_volume_basis" CHECK (target_volume_basis IN ('PreBoil', 'PostBoil', 'IntoFermenter', 'Packaged')),
    CONSTRAINT "ck_recipe_version_value_target_og_brix" CHECK (target_og_brix <> 'NaN'::numeric AND target_og_brix >= 0 AND target_og_brix <= 100),
    CONSTRAINT "ck_recipe_version_value_target_fg_brix" CHECK (target_fg_brix <> 'NaN'::numeric AND target_fg_brix <= 100),
    CONSTRAINT "ck_recipe_version_value_target_abv_percent" CHECK (target_abv_percent <> 'NaN'::numeric AND target_abv_percent >= 0 AND target_abv_percent <= 100),
    CONSTRAINT "ck_recipe_version_value_target_ibu" CHECK (target_ibu <> 'NaN'::numeric AND target_ibu >= 0),
    CONSTRAINT "ck_recipe_version_value_target_color_ebc" CHECK (target_color_ebc <> 'NaN'::numeric AND target_color_ebc >= 0),
    CONSTRAINT "ck_recipe_version_value_efficiency_percent" CHECK (efficiency_percent <> 'NaN'::numeric AND efficiency_percent >= 0 AND efficiency_percent <= 100),
    CONSTRAINT "ck_recipe_version_value_efficiency_basis" CHECK (efficiency_basis IN ('MashExtraction', 'IntoFermenter')),
    CONSTRAINT "ck_recipe_version_value_source_kind" CHECK (btrim(source_kind) <> ''),
    CONSTRAINT "ck_recipe_version_value_source_url" CHECK (btrim(source_url) <> ''),
    CONSTRAINT "ck_recipe_version_value_source_name" CHECK (btrim(source_name) <> ''),
    CONSTRAINT "ck_recipe_version_value_source_author" CHECK (btrim(source_author) <> ''),
    CONSTRAINT "ck_recipe_version_value_source_format" CHECK (btrim(source_format) <> ''),
    CONSTRAINT "ck_recipe_version_volume_basis" CHECK ((target_volume_ml IS NULL) = (target_volume_basis IS NULL)),
    CONSTRAINT "ck_recipe_version_efficiency_basis" CHECK ((efficiency_percent IS NULL) = (efficiency_basis IS NULL))
);
CREATE TABLE "brew"."recipe_ingredient" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "recipe_version_id" uuid NOT NULL,
    "canonical_ingredient_id" uuid,
    "original_name" text NOT NULL,
    "amount" numeric(18,6) NOT NULL,
    "unit" varchar(40) NOT NULL,
    "ingredient_kind" varchar(40),
    "manufacturer_name" text,
    "country_of_origin" text,
    "form" text,
    "crop_year" integer,
    "alpha_acid_percent" numeric(18,6),
    "color_ebc" numeric(18,6),
    "extract_percent" numeric(18,6),
    "extract_basis" varchar(40),
    "moisture_percent" numeric(18,6),
    "concentration_percent" numeric(18,6),
    "concentration_basis" varchar(40),
    "density_g_per_ml" numeric(18,6),
    "grain_state" varchar(40),
    "position" integer NOT NULL,
    "stage" varchar(40) NOT NULL,
    "notes" text,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_recipe_ingredient" PRIMARY KEY ("id"),
    CONSTRAINT "uq_recipe_ingredient_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_recipe_ingredient_anchor_user_id_recipe_version_id_id" UNIQUE ("user_id", "recipe_version_id", "id"),
    CONSTRAINT "ck_recipe_ingredient_value_original_name" CHECK (btrim(original_name) <> ''),
    CONSTRAINT "ck_recipe_ingredient_value_amount" CHECK (amount <> 'NaN'::numeric AND amount >= 0),
    CONSTRAINT "ck_recipe_ingredient_value_unit" CHECK (unit IN ('g', 'ml', 'each')),
    CONSTRAINT "ck_recipe_ingredient_value_ingredient_kind" CHECK (ingredient_kind IN ('Malt', 'Hop', 'Yeast', 'WaterAddition', 'Adjunct', 'FiningOrProcessingAid', 'Other')),
    CONSTRAINT "ck_recipe_ingredient_value_manufacturer_name" CHECK (btrim(manufacturer_name) <> ''),
    CONSTRAINT "ck_recipe_ingredient_value_country_of_origin" CHECK (btrim(country_of_origin) <> ''),
    CONSTRAINT "ck_recipe_ingredient_value_form" CHECK (btrim(form) <> ''),
    CONSTRAINT "ck_recipe_ingredient_value_crop_year" CHECK (crop_year >= 1900),
    CONSTRAINT "ck_recipe_ingredient_value_alpha_acid_percent" CHECK (alpha_acid_percent <> 'NaN'::numeric AND alpha_acid_percent >= 0 AND alpha_acid_percent <= 100),
    CONSTRAINT "ck_recipe_ingredient_value_color_ebc" CHECK (color_ebc <> 'NaN'::numeric AND color_ebc >= 0),
    CONSTRAINT "ck_recipe_ingredient_value_extract_percent" CHECK (extract_percent <> 'NaN'::numeric AND extract_percent >= 0 AND extract_percent <= 100),
    CONSTRAINT "ck_recipe_ingredient_value_extract_basis" CHECK (extract_basis IN ('AsIs', 'DryBasis', 'Unknown')),
    CONSTRAINT "ck_recipe_ingredient_value_moisture_percent" CHECK (moisture_percent <> 'NaN'::numeric AND moisture_percent >= 0 AND moisture_percent <= 100),
    CONSTRAINT "ck_recipe_ingredient_value_concentration_percent" CHECK (concentration_percent <> 'NaN'::numeric AND concentration_percent >= 0 AND concentration_percent <= 100),
    CONSTRAINT "ck_recipe_ingredient_value_concentration_basis" CHECK (concentration_basis IN ('MassFraction', 'VolumeFraction', 'Unknown')),
    CONSTRAINT "ck_recipe_ingredient_value_density_g_per_ml" CHECK (density_g_per_ml <> 'NaN'::numeric AND density_g_per_ml >= 0),
    CONSTRAINT "ck_recipe_ingredient_value_grain_state" CHECK (grain_state IN ('Whole', 'Milled')),
    CONSTRAINT "ck_recipe_ingredient_value_position" CHECK (position >= 0),
    CONSTRAINT "ck_recipe_ingredient_value_stage" CHECK (stage IN ('Mash', 'Boil', 'Whirlpool', 'Fermentation', 'Packaging', 'WaterTreatment', 'Other')),
    CONSTRAINT "ck_recipe_ingredient_value_notes" CHECK (btrim(notes) <> ''),
    CONSTRAINT "ck_recipe_ingredient_count" CHECK (unit <> 'each' OR amount = trunc(amount)),
    CONSTRAINT "ck_recipe_ingredient_density_positive" CHECK (density_g_per_ml IS NULL OR density_g_per_ml > 0),
    CONSTRAINT "ck_recipe_ingredient_extract_basis" CHECK (extract_percent IS NULL OR extract_basis IS NOT NULL),
    CONSTRAINT "ck_recipe_ingredient_concentration_basis" CHECK (concentration_percent IS NULL OR concentration_basis IS NOT NULL),
    CONSTRAINT "ck_recipe_ingredient_positive_quantity" CHECK (amount > 0)
);
CREATE TABLE "brew"."recipe_step" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "recipe_version_id" uuid NOT NULL,
    "parent_step_id" uuid,
    "ingredient_id" uuid,
    "kind" varchar(40) NOT NULL,
    "position" integer NOT NULL,
    "name" text NOT NULL,
    "description" text,
    "duration_seconds" integer,
    "relative_offset_seconds" integer,
    "temperature_min_c" numeric(18,6),
    "temperature_max_c" numeric(18,6),
    "ph_min" numeric(18,6),
    "ph_max" numeric(18,6),
    "expected_measurement" varchar(40),
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_recipe_step" PRIMARY KEY ("id"),
    CONSTRAINT "uq_recipe_step_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_recipe_step_anchor_user_id_recipe_version_id_id" UNIQUE ("user_id", "recipe_version_id", "id"),
    CONSTRAINT "ck_recipe_step_value_kind" CHECK (kind IN ('Action', 'Timed', 'Wait', 'Measurement', 'Heating', 'Fermentation')),
    CONSTRAINT "ck_recipe_step_value_position" CHECK (position >= 0),
    CONSTRAINT "ck_recipe_step_value_name" CHECK (btrim(name) <> ''),
    CONSTRAINT "ck_recipe_step_value_description" CHECK (btrim(description) <> ''),
    CONSTRAINT "ck_recipe_step_value_duration_seconds" CHECK (duration_seconds >= 0),
    CONSTRAINT "ck_recipe_step_value_relative_offset_seconds" CHECK (relative_offset_seconds >= 0),
    CONSTRAINT "ck_recipe_step_value_temperature_min_c" CHECK (temperature_min_c <> 'NaN'::numeric AND temperature_min_c >= -273.15),
    CONSTRAINT "ck_recipe_step_value_temperature_max_c" CHECK (temperature_max_c <> 'NaN'::numeric AND temperature_max_c >= -273.15),
    CONSTRAINT "ck_recipe_step_value_ph_min" CHECK (ph_min <> 'NaN'::numeric AND ph_min >= 0 AND ph_min <= 14),
    CONSTRAINT "ck_recipe_step_value_ph_max" CHECK (ph_max <> 'NaN'::numeric AND ph_max >= 0 AND ph_max <= 14),
    CONSTRAINT "ck_recipe_step_value_expected_measurement" CHECK (expected_measurement IN ('Density', 'PH', 'Temperature', 'Volume', 'Other')),
    CONSTRAINT "ck_recipe_step_temperature_min_c_range" CHECK (temperature_min_c IS NULL OR temperature_max_c IS NULL OR temperature_min_c <= temperature_max_c),
    CONSTRAINT "ck_recipe_step_ph_min_range" CHECK (ph_min IS NULL OR ph_max IS NULL OR ph_min <= ph_max),
    CONSTRAINT "ck_recipe_step_not_self" CHECK (parent_step_id IS NULL OR parent_step_id <> id)
);
CREATE TABLE "brew"."brew_plan" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "source_recipe_version_id" uuid NOT NULL,
    "source_recipe_name" text NOT NULL,
    "name" text NOT NULL,
    "status" varchar(40) NOT NULL,
    "scheduled_on" date,
    "scheduled_at" timestamptz,
    "schedule_time_zone" text,
    "schedule_precision" varchar(40) DEFAULT 'Unscheduled' NOT NULL,
    "frozen_at" timestamptz,
    "current_calculation_id" uuid,
    "notes" text,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    "archived_at" timestamptz,
    "current_revision_id" uuid NOT NULL,
    "frozen_revision_id" uuid,
    CONSTRAINT "pk_brew_plan" PRIMARY KEY ("id"),
    CONSTRAINT "uq_brew_plan_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_brew_plan_anchor_user_id_id_source_recipe_version_id" UNIQUE ("user_id", "id", "source_recipe_version_id"),
    CONSTRAINT "uq_brew_plan_anchor_user_id_id_frozen_revision_id" UNIQUE ("user_id", "id", "frozen_revision_id"),
    CONSTRAINT "ck_brew_plan_value_source_recipe_name" CHECK (btrim(source_recipe_name) <> ''),
    CONSTRAINT "ck_brew_plan_value_name" CHECK (btrim(name) <> ''),
    CONSTRAINT "ck_brew_plan_value_status" CHECK (status IN ('Draft', 'Planned', 'Started', 'Cancelled', 'Completed')),
    CONSTRAINT "ck_brew_plan_value_schedule_time_zone" CHECK (btrim(schedule_time_zone) <> ''),
    CONSTRAINT "ck_brew_plan_value_schedule_precision" CHECK (schedule_precision IN ('Unscheduled', 'Date', 'Instant')),
    CONSTRAINT "ck_brew_plan_value_notes" CHECK (btrim(notes) <> ''),
    CONSTRAINT "ck_brew_plan_value_concurrency_version" CHECK (concurrency_version >= 1),
    CONSTRAINT "ck_brew_plan_schedule" CHECK ((schedule_precision = 'Unscheduled' AND scheduled_on IS NULL AND scheduled_at IS NULL AND schedule_time_zone IS NULL) OR (schedule_precision = 'Date' AND scheduled_on IS NOT NULL AND scheduled_at IS NULL AND schedule_time_zone IS NOT NULL) OR (schedule_precision = 'Instant' AND scheduled_on IS NOT NULL AND scheduled_at IS NOT NULL AND schedule_time_zone IS NOT NULL)),
    CONSTRAINT "ck_brew_plan_frozen_revision" CHECK ((frozen_at IS NULL) = (frozen_revision_id IS NULL) AND (frozen_revision_id IS NULL OR frozen_revision_id = current_revision_id))
);
CREATE TABLE "brew"."brew_plan_ingredient" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "brew_plan_id" uuid NOT NULL,
    "source_recipe_version_id" uuid NOT NULL,
    "source_ingredient_id" uuid,
    "canonical_ingredient_id" uuid,
    "unmapped_package_id" uuid,
    "original_name" text NOT NULL,
    "amount" numeric(18,6) NOT NULL,
    "unit" varchar(40) NOT NULL,
    "ingredient_kind" varchar(40),
    "manufacturer_name" text,
    "country_of_origin" text,
    "form" text,
    "crop_year" integer,
    "alpha_acid_percent" numeric(18,6),
    "color_ebc" numeric(18,6),
    "extract_percent" numeric(18,6),
    "extract_basis" varchar(40),
    "moisture_percent" numeric(18,6),
    "concentration_percent" numeric(18,6),
    "concentration_basis" varchar(40),
    "density_g_per_ml" numeric(18,6),
    "grain_state" varchar(40),
    "ingredient_reference_id" uuid,
    "property_basis" varchar(40) NOT NULL,
    "stock_mode" varchar(40) NOT NULL,
    "position" integer NOT NULL,
    "stage" varchar(40) NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "plan_revision_id" uuid NOT NULL,
    CONSTRAINT "pk_brew_plan_ingredient" PRIMARY KEY ("id"),
    CONSTRAINT "uq_brew_plan_ingredient_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_brew_plan_ingredient_anchor_user_id_brew_plan_i_9392b48e377a" UNIQUE ("user_id", "brew_plan_id", "plan_revision_id", "id"),
    CONSTRAINT "ck_brew_plan_ingredient_value_original_name" CHECK (btrim(original_name) <> ''),
    CONSTRAINT "ck_brew_plan_ingredient_value_amount" CHECK (amount <> 'NaN'::numeric AND amount >= 0),
    CONSTRAINT "ck_brew_plan_ingredient_value_unit" CHECK (unit IN ('g', 'ml', 'each')),
    CONSTRAINT "ck_brew_plan_ingredient_value_ingredient_kind" CHECK (ingredient_kind IN ('Malt', 'Hop', 'Yeast', 'WaterAddition', 'Adjunct', 'FiningOrProcessingAid', 'Other')),
    CONSTRAINT "ck_brew_plan_ingredient_value_manufacturer_name" CHECK (btrim(manufacturer_name) <> ''),
    CONSTRAINT "ck_brew_plan_ingredient_value_country_of_origin" CHECK (btrim(country_of_origin) <> ''),
    CONSTRAINT "ck_brew_plan_ingredient_value_form" CHECK (btrim(form) <> ''),
    CONSTRAINT "ck_brew_plan_ingredient_value_crop_year" CHECK (crop_year >= 1900),
    CONSTRAINT "ck_brew_plan_ingredient_value_alpha_acid_percent" CHECK (alpha_acid_percent <> 'NaN'::numeric AND alpha_acid_percent >= 0 AND alpha_acid_percent <= 100),
    CONSTRAINT "ck_brew_plan_ingredient_value_color_ebc" CHECK (color_ebc <> 'NaN'::numeric AND color_ebc >= 0),
    CONSTRAINT "ck_brew_plan_ingredient_value_extract_percent" CHECK (extract_percent <> 'NaN'::numeric AND extract_percent >= 0 AND extract_percent <= 100),
    CONSTRAINT "ck_brew_plan_ingredient_value_extract_basis" CHECK (extract_basis IN ('AsIs', 'DryBasis', 'Unknown')),
    CONSTRAINT "ck_brew_plan_ingredient_value_moisture_percent" CHECK (moisture_percent <> 'NaN'::numeric AND moisture_percent >= 0 AND moisture_percent <= 100),
    CONSTRAINT "ck_brew_plan_ingredient_value_concentration_percent" CHECK (concentration_percent <> 'NaN'::numeric AND concentration_percent >= 0 AND concentration_percent <= 100),
    CONSTRAINT "ck_brew_plan_ingredient_value_concentration_basis" CHECK (concentration_basis IN ('MassFraction', 'VolumeFraction', 'Unknown')),
    CONSTRAINT "ck_brew_plan_ingredient_value_density_g_per_ml" CHECK (density_g_per_ml <> 'NaN'::numeric AND density_g_per_ml >= 0),
    CONSTRAINT "ck_brew_plan_ingredient_value_grain_state" CHECK (grain_state IN ('Whole', 'Milled')),
    CONSTRAINT "ck_brew_plan_ingredient_value_property_basis" CHECK (property_basis IN ('Package', 'Recipe', 'Reference', 'Explicit', 'Unknown')),
    CONSTRAINT "ck_brew_plan_ingredient_value_stock_mode" CHECK (stock_mode IN ('Tracked', 'AssumedAvailable')),
    CONSTRAINT "ck_brew_plan_ingredient_value_position" CHECK (position >= 0),
    CONSTRAINT "ck_brew_plan_ingredient_value_stage" CHECK (stage IN ('Mash', 'Boil', 'Whirlpool', 'Fermentation', 'Packaging', 'WaterTreatment', 'Other')),
    CONSTRAINT "ck_brew_plan_ingredient_unmapped_tracked" CHECK (canonical_ingredient_id IS NOT NULL OR stock_mode = 'AssumedAvailable' OR unmapped_package_id IS NOT NULL),
    CONSTRAINT "ck_brew_plan_ingredient_count" CHECK (unit <> 'each' OR amount = trunc(amount)),
    CONSTRAINT "ck_brew_plan_ingredient_density_positive" CHECK (density_g_per_ml IS NULL OR density_g_per_ml > 0),
    CONSTRAINT "ck_brew_plan_ingredient_extract_basis" CHECK (extract_percent IS NULL OR extract_basis IS NOT NULL),
    CONSTRAINT "ck_brew_plan_ingredient_concentration_basis" CHECK (concentration_percent IS NULL OR concentration_basis IS NOT NULL),
    CONSTRAINT "ck_brew_plan_ingredient_positive_quantity" CHECK (amount > 0)
);
CREATE TABLE "brew"."brew_plan_step" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "brew_plan_id" uuid NOT NULL,
    "source_recipe_version_id" uuid NOT NULL,
    "source_step_id" uuid,
    "parent_step_id" uuid,
    "ingredient_id" uuid,
    "kind" varchar(40) NOT NULL,
    "position" integer NOT NULL,
    "name" text NOT NULL,
    "description" text,
    "duration_seconds" integer,
    "relative_offset_seconds" integer,
    "temperature_min_c" numeric(18,6),
    "temperature_max_c" numeric(18,6),
    "ph_min" numeric(18,6),
    "ph_max" numeric(18,6),
    "expected_measurement" varchar(40),
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "plan_revision_id" uuid NOT NULL,
    CONSTRAINT "pk_brew_plan_step" PRIMARY KEY ("id"),
    CONSTRAINT "uq_brew_plan_step_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_brew_plan_step_anchor_user_id_brew_plan_id_plan_62dadaf8a052" UNIQUE ("user_id", "brew_plan_id", "plan_revision_id", "id"),
    CONSTRAINT "ck_brew_plan_step_value_kind" CHECK (kind IN ('Action', 'Timed', 'Wait', 'Measurement', 'Heating', 'Fermentation')),
    CONSTRAINT "ck_brew_plan_step_value_position" CHECK (position >= 0),
    CONSTRAINT "ck_brew_plan_step_value_name" CHECK (btrim(name) <> ''),
    CONSTRAINT "ck_brew_plan_step_value_description" CHECK (btrim(description) <> ''),
    CONSTRAINT "ck_brew_plan_step_value_duration_seconds" CHECK (duration_seconds >= 0),
    CONSTRAINT "ck_brew_plan_step_value_relative_offset_seconds" CHECK (relative_offset_seconds >= 0),
    CONSTRAINT "ck_brew_plan_step_value_temperature_min_c" CHECK (temperature_min_c <> 'NaN'::numeric AND temperature_min_c >= -273.15),
    CONSTRAINT "ck_brew_plan_step_value_temperature_max_c" CHECK (temperature_max_c <> 'NaN'::numeric AND temperature_max_c >= -273.15),
    CONSTRAINT "ck_brew_plan_step_value_ph_min" CHECK (ph_min <> 'NaN'::numeric AND ph_min >= 0 AND ph_min <= 14),
    CONSTRAINT "ck_brew_plan_step_value_ph_max" CHECK (ph_max <> 'NaN'::numeric AND ph_max >= 0 AND ph_max <= 14),
    CONSTRAINT "ck_brew_plan_step_value_expected_measurement" CHECK (expected_measurement IN ('Density', 'PH', 'Temperature', 'Volume', 'Other')),
    CONSTRAINT "ck_brew_plan_step_temperature_min_c_range" CHECK (temperature_min_c IS NULL OR temperature_max_c IS NULL OR temperature_min_c <= temperature_max_c),
    CONSTRAINT "ck_brew_plan_step_ph_min_range" CHECK (ph_min IS NULL OR ph_max IS NULL OR ph_min <= ph_max),
    CONSTRAINT "ck_brew_plan_step_not_self" CHECK (parent_step_id IS NULL OR parent_step_id <> id)
);
CREATE TABLE "brew"."brew_plan_equipment" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "brew_plan_id" uuid NOT NULL,
    "equipment_id" uuid NOT NULL,
    "power_id" uuid,
    "role" text NOT NULL,
    "name_snapshot" text NOT NULL,
    "capacity_ml" numeric(18,6),
    "working_min_ml" numeric(18,6),
    "working_max_ml" numeric(18,6),
    "fermentation_max_ml" numeric(18,6),
    "watts" integer,
    "heating_c_per_second" numeric(18,6),
    "boil_off_ml_per_hour" numeric(18,6),
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "plan_revision_id" uuid NOT NULL,
    CONSTRAINT "pk_brew_plan_equipment" PRIMARY KEY ("id"),
    CONSTRAINT "uq_brew_plan_equipment_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_brew_plan_equipment_role_equipment" UNIQUE ("user_id", "brew_plan_id", "plan_revision_id", "role", "equipment_id"),
    CONSTRAINT "uq_brew_plan_equipment_anchor_user_id_brew_plan_id_99612d0957af" UNIQUE ("user_id", "brew_plan_id", "plan_revision_id", "id"),
    CONSTRAINT "ck_brew_plan_equipment_value_role" CHECK (btrim(role) <> ''),
    CONSTRAINT "ck_brew_plan_equipment_value_name_snapshot" CHECK (btrim(name_snapshot) <> ''),
    CONSTRAINT "ck_brew_plan_equipment_value_capacity_ml" CHECK (capacity_ml <> 'NaN'::numeric AND capacity_ml >= 0),
    CONSTRAINT "ck_brew_plan_equipment_value_working_min_ml" CHECK (working_min_ml <> 'NaN'::numeric AND working_min_ml >= 0),
    CONSTRAINT "ck_brew_plan_equipment_value_working_max_ml" CHECK (working_max_ml <> 'NaN'::numeric AND working_max_ml >= 0),
    CONSTRAINT "ck_brew_plan_equipment_value_fermentation_max_ml" CHECK (fermentation_max_ml <> 'NaN'::numeric AND fermentation_max_ml >= 0),
    CONSTRAINT "ck_brew_plan_equipment_value_watts" CHECK (watts >= 1),
    CONSTRAINT "ck_brew_plan_equipment_value_heating_c_per_second" CHECK (heating_c_per_second <> 'NaN'::numeric AND heating_c_per_second >= 0),
    CONSTRAINT "ck_brew_plan_equipment_value_boil_off_ml_per_hour" CHECK (boil_off_ml_per_hour <> 'NaN'::numeric AND boil_off_ml_per_hour >= 0),
    CONSTRAINT "ck_brew_plan_equipment_working_min_ml_range" CHECK (working_min_ml IS NULL OR working_max_ml IS NULL OR working_min_ml <= working_max_ml)
);
CREATE TABLE "brew"."brew_plan_water" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "brew_plan_id" uuid NOT NULL,
    "kind" varchar(40) NOT NULL,
    "water_profile_id" uuid,
    "source_name" text,
    "volume_ml" numeric(18,6),
    "source_ca_ppm" numeric(18,6),
    "source_mg_ppm" numeric(18,6),
    "source_na_ppm" numeric(18,6),
    "source_cl_ppm" numeric(18,6),
    "source_so4_ppm" numeric(18,6),
    "source_hco3_ppm" numeric(18,6),
    "source_ph" numeric(18,6),
    "target_ca_min_ppm" numeric(18,6),
    "target_ca_max_ppm" numeric(18,6),
    "target_mg_min_ppm" numeric(18,6),
    "target_mg_max_ppm" numeric(18,6),
    "target_na_min_ppm" numeric(18,6),
    "target_na_max_ppm" numeric(18,6),
    "target_cl_min_ppm" numeric(18,6),
    "target_cl_max_ppm" numeric(18,6),
    "target_so4_min_ppm" numeric(18,6),
    "target_so4_max_ppm" numeric(18,6),
    "target_hco3_min_ppm" numeric(18,6),
    "target_hco3_max_ppm" numeric(18,6),
    "predicted_ca_ppm" numeric(18,6),
    "predicted_mg_ppm" numeric(18,6),
    "predicted_na_ppm" numeric(18,6),
    "predicted_cl_ppm" numeric(18,6),
    "predicted_so4_ppm" numeric(18,6),
    "predicted_hco3_ppm" numeric(18,6),
    "treatment_state" varchar(40) NOT NULL,
    "calculation_method" text,
    "notes" text,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "plan_revision_id" uuid NOT NULL,
    CONSTRAINT "pk_brew_plan_water" PRIMARY KEY ("id"),
    CONSTRAINT "uq_brew_plan_water_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_brew_plan_water_group" UNIQUE ("user_id", "brew_plan_id", "plan_revision_id", "kind"),
    CONSTRAINT "uq_brew_plan_water_anchor_user_id_brew_plan_id_pla_7d5c8e37031e" UNIQUE ("user_id", "brew_plan_id", "plan_revision_id", "id"),
    CONSTRAINT "ck_brew_plan_water_value_kind" CHECK (kind IN ('Mash', 'Sparge')),
    CONSTRAINT "ck_brew_plan_water_value_source_name" CHECK (btrim(source_name) <> ''),
    CONSTRAINT "ck_brew_plan_water_value_volume_ml" CHECK (volume_ml <> 'NaN'::numeric AND volume_ml >= 0),
    CONSTRAINT "ck_brew_plan_water_value_source_ca_ppm" CHECK (source_ca_ppm <> 'NaN'::numeric AND source_ca_ppm >= 0),
    CONSTRAINT "ck_brew_plan_water_value_source_mg_ppm" CHECK (source_mg_ppm <> 'NaN'::numeric AND source_mg_ppm >= 0),
    CONSTRAINT "ck_brew_plan_water_value_source_na_ppm" CHECK (source_na_ppm <> 'NaN'::numeric AND source_na_ppm >= 0),
    CONSTRAINT "ck_brew_plan_water_value_source_cl_ppm" CHECK (source_cl_ppm <> 'NaN'::numeric AND source_cl_ppm >= 0),
    CONSTRAINT "ck_brew_plan_water_value_source_so4_ppm" CHECK (source_so4_ppm <> 'NaN'::numeric AND source_so4_ppm >= 0),
    CONSTRAINT "ck_brew_plan_water_value_source_hco3_ppm" CHECK (source_hco3_ppm <> 'NaN'::numeric AND source_hco3_ppm >= 0),
    CONSTRAINT "ck_brew_plan_water_value_source_ph" CHECK (source_ph <> 'NaN'::numeric AND source_ph >= 0 AND source_ph <= 14),
    CONSTRAINT "ck_brew_plan_water_value_target_ca_min_ppm" CHECK (target_ca_min_ppm <> 'NaN'::numeric AND target_ca_min_ppm >= 0),
    CONSTRAINT "ck_brew_plan_water_value_target_ca_max_ppm" CHECK (target_ca_max_ppm <> 'NaN'::numeric AND target_ca_max_ppm >= 0),
    CONSTRAINT "ck_brew_plan_water_value_target_mg_min_ppm" CHECK (target_mg_min_ppm <> 'NaN'::numeric AND target_mg_min_ppm >= 0),
    CONSTRAINT "ck_brew_plan_water_value_target_mg_max_ppm" CHECK (target_mg_max_ppm <> 'NaN'::numeric AND target_mg_max_ppm >= 0),
    CONSTRAINT "ck_brew_plan_water_value_target_na_min_ppm" CHECK (target_na_min_ppm <> 'NaN'::numeric AND target_na_min_ppm >= 0),
    CONSTRAINT "ck_brew_plan_water_value_target_na_max_ppm" CHECK (target_na_max_ppm <> 'NaN'::numeric AND target_na_max_ppm >= 0),
    CONSTRAINT "ck_brew_plan_water_value_target_cl_min_ppm" CHECK (target_cl_min_ppm <> 'NaN'::numeric AND target_cl_min_ppm >= 0),
    CONSTRAINT "ck_brew_plan_water_value_target_cl_max_ppm" CHECK (target_cl_max_ppm <> 'NaN'::numeric AND target_cl_max_ppm >= 0),
    CONSTRAINT "ck_brew_plan_water_value_target_so4_min_ppm" CHECK (target_so4_min_ppm <> 'NaN'::numeric AND target_so4_min_ppm >= 0),
    CONSTRAINT "ck_brew_plan_water_value_target_so4_max_ppm" CHECK (target_so4_max_ppm <> 'NaN'::numeric AND target_so4_max_ppm >= 0),
    CONSTRAINT "ck_brew_plan_water_value_target_hco3_min_ppm" CHECK (target_hco3_min_ppm <> 'NaN'::numeric AND target_hco3_min_ppm >= 0),
    CONSTRAINT "ck_brew_plan_water_value_target_hco3_max_ppm" CHECK (target_hco3_max_ppm <> 'NaN'::numeric AND target_hco3_max_ppm >= 0),
    CONSTRAINT "ck_brew_plan_water_value_predicted_ca_ppm" CHECK (predicted_ca_ppm <> 'NaN'::numeric AND predicted_ca_ppm >= 0),
    CONSTRAINT "ck_brew_plan_water_value_predicted_mg_ppm" CHECK (predicted_mg_ppm <> 'NaN'::numeric AND predicted_mg_ppm >= 0),
    CONSTRAINT "ck_brew_plan_water_value_predicted_na_ppm" CHECK (predicted_na_ppm <> 'NaN'::numeric AND predicted_na_ppm >= 0),
    CONSTRAINT "ck_brew_plan_water_value_predicted_cl_ppm" CHECK (predicted_cl_ppm <> 'NaN'::numeric AND predicted_cl_ppm >= 0),
    CONSTRAINT "ck_brew_plan_water_value_predicted_so4_ppm" CHECK (predicted_so4_ppm <> 'NaN'::numeric AND predicted_so4_ppm >= 0),
    CONSTRAINT "ck_brew_plan_water_value_predicted_hco3_ppm" CHECK (predicted_hco3_ppm <> 'NaN'::numeric AND predicted_hco3_ppm >= 0),
    CONSTRAINT "ck_brew_plan_water_value_treatment_state" CHECK (treatment_state IN ('NotCalculated', 'Calculated', 'UnknownSource', 'Incomplete')),
    CONSTRAINT "ck_brew_plan_water_value_calculation_method" CHECK (btrim(calculation_method) <> ''),
    CONSTRAINT "ck_brew_plan_water_value_notes" CHECK (btrim(notes) <> ''),
    CONSTRAINT "ck_brew_plan_water_target_ca_min_ppm_range" CHECK (target_ca_min_ppm IS NULL OR target_ca_max_ppm IS NULL OR target_ca_min_ppm <= target_ca_max_ppm),
    CONSTRAINT "ck_brew_plan_water_target_mg_min_ppm_range" CHECK (target_mg_min_ppm IS NULL OR target_mg_max_ppm IS NULL OR target_mg_min_ppm <= target_mg_max_ppm),
    CONSTRAINT "ck_brew_plan_water_target_na_min_ppm_range" CHECK (target_na_min_ppm IS NULL OR target_na_max_ppm IS NULL OR target_na_min_ppm <= target_na_max_ppm),
    CONSTRAINT "ck_brew_plan_water_target_cl_min_ppm_range" CHECK (target_cl_min_ppm IS NULL OR target_cl_max_ppm IS NULL OR target_cl_min_ppm <= target_cl_max_ppm),
    CONSTRAINT "ck_brew_plan_water_target_so4_min_ppm_range" CHECK (target_so4_min_ppm IS NULL OR target_so4_max_ppm IS NULL OR target_so4_min_ppm <= target_so4_max_ppm),
    CONSTRAINT "ck_brew_plan_water_target_hco3_min_ppm_range" CHECK (target_hco3_min_ppm IS NULL OR target_hco3_max_ppm IS NULL OR target_hco3_min_ppm <= target_hco3_max_ppm)
);
CREATE TABLE "brew"."brew_plan_water_addition" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "brew_plan_id" uuid NOT NULL,
    "water_group_id" uuid NOT NULL,
    "ingredient_id" uuid NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "plan_revision_id" uuid NOT NULL,
    CONSTRAINT "pk_brew_plan_water_addition" PRIMARY KEY ("id"),
    CONSTRAINT "uq_brew_plan_water_addition_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_brew_plan_water_addition_ingredient" UNIQUE ("user_id", "brew_plan_id", "plan_revision_id", "ingredient_id")
);
CREATE TABLE "brew"."inventory_item" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "canonical_ingredient_id" uuid,
    "original_name" text NOT NULL,
    "initial_amount" numeric(18,6) NOT NULL,
    "initial_unit" varchar(40) NOT NULL,
    "current_amount" numeric(18,6) NOT NULL,
    "ingredient_kind" varchar(40),
    "manufacturer_name" text,
    "country_of_origin" text,
    "form" text,
    "crop_year" integer,
    "alpha_acid_percent" numeric(18,6),
    "color_ebc" numeric(18,6),
    "extract_percent" numeric(18,6),
    "extract_basis" varchar(40),
    "moisture_percent" numeric(18,6),
    "concentration_percent" numeric(18,6),
    "concentration_basis" varchar(40),
    "density_g_per_ml" numeric(18,6),
    "grain_state" varchar(40),
    "package_state" varchar(40) DEFAULT 'Unknown' NOT NULL,
    "purchased_on" date,
    "opened_on" date,
    "best_before" date,
    "milled_on" date,
    "storage_location" text,
    "shopping_list_item_id" uuid,
    "current_valuation_id" uuid,
    "notes" text,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    "archived_at" timestamptz,
    CONSTRAINT "pk_inventory_item" PRIMARY KEY ("id"),
    CONSTRAINT "uq_inventory_item_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "ck_inventory_item_value_original_name" CHECK (btrim(original_name) <> ''),
    CONSTRAINT "ck_inventory_item_value_initial_amount" CHECK (initial_amount <> 'NaN'::numeric AND initial_amount >= 0),
    CONSTRAINT "ck_inventory_item_value_initial_unit" CHECK (initial_unit IN ('g', 'ml', 'each')),
    CONSTRAINT "ck_inventory_item_value_current_amount" CHECK (current_amount <> 'NaN'::numeric AND current_amount >= 0),
    CONSTRAINT "ck_inventory_item_value_ingredient_kind" CHECK (ingredient_kind IN ('Malt', 'Hop', 'Yeast', 'WaterAddition', 'Adjunct', 'FiningOrProcessingAid', 'Other')),
    CONSTRAINT "ck_inventory_item_value_manufacturer_name" CHECK (btrim(manufacturer_name) <> ''),
    CONSTRAINT "ck_inventory_item_value_country_of_origin" CHECK (btrim(country_of_origin) <> ''),
    CONSTRAINT "ck_inventory_item_value_form" CHECK (btrim(form) <> ''),
    CONSTRAINT "ck_inventory_item_value_crop_year" CHECK (crop_year >= 1900),
    CONSTRAINT "ck_inventory_item_value_alpha_acid_percent" CHECK (alpha_acid_percent <> 'NaN'::numeric AND alpha_acid_percent >= 0 AND alpha_acid_percent <= 100),
    CONSTRAINT "ck_inventory_item_value_color_ebc" CHECK (color_ebc <> 'NaN'::numeric AND color_ebc >= 0),
    CONSTRAINT "ck_inventory_item_value_extract_percent" CHECK (extract_percent <> 'NaN'::numeric AND extract_percent >= 0 AND extract_percent <= 100),
    CONSTRAINT "ck_inventory_item_value_extract_basis" CHECK (extract_basis IN ('AsIs', 'DryBasis', 'Unknown')),
    CONSTRAINT "ck_inventory_item_value_moisture_percent" CHECK (moisture_percent <> 'NaN'::numeric AND moisture_percent >= 0 AND moisture_percent <= 100),
    CONSTRAINT "ck_inventory_item_value_concentration_percent" CHECK (concentration_percent <> 'NaN'::numeric AND concentration_percent >= 0 AND concentration_percent <= 100),
    CONSTRAINT "ck_inventory_item_value_concentration_basis" CHECK (concentration_basis IN ('MassFraction', 'VolumeFraction', 'Unknown')),
    CONSTRAINT "ck_inventory_item_value_density_g_per_ml" CHECK (density_g_per_ml <> 'NaN'::numeric AND density_g_per_ml >= 0),
    CONSTRAINT "ck_inventory_item_value_grain_state" CHECK (grain_state IN ('Whole', 'Milled')),
    CONSTRAINT "ck_inventory_item_value_package_state" CHECK (package_state IN ('Sealed', 'Open', 'Unknown')),
    CONSTRAINT "ck_inventory_item_value_storage_location" CHECK (btrim(storage_location) <> ''),
    CONSTRAINT "ck_inventory_item_value_notes" CHECK (btrim(notes) <> ''),
    CONSTRAINT "ck_inventory_item_value_concurrency_version" CHECK (concurrency_version >= 1),
    CONSTRAINT "ck_inventory_item_initial_count" CHECK (initial_unit <> 'each' OR initial_amount = trunc(initial_amount)),
    CONSTRAINT "ck_inventory_item_density_positive" CHECK (density_g_per_ml IS NULL OR density_g_per_ml > 0),
    CONSTRAINT "ck_inventory_item_extract_basis" CHECK (extract_percent IS NULL OR extract_basis IS NOT NULL),
    CONSTRAINT "ck_inventory_item_concentration_basis" CHECK (concentration_percent IS NULL OR concentration_basis IS NOT NULL),
    CONSTRAINT "ck_inventory_item_current_count" CHECK (initial_unit <> 'each' OR current_amount = trunc(current_amount)),
    CONSTRAINT "ck_inventory_item_initial_positive" CHECK (initial_amount > 0),
    CONSTRAINT "ck_inventory_item_open_date" CHECK (opened_on IS NULL OR package_state = 'Open')
);
CREATE TABLE "brew"."inventory_valuation" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "inventory_item_id" uuid NOT NULL,
    "price" numeric(18,4) NOT NULL,
    "currency" char(3) NOT NULL,
    "basis_amount" numeric(18,6) NOT NULL,
    "basis_unit" varchar(40) NOT NULL,
    "source" text NOT NULL,
    "operation_id" uuid NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_inventory_valuation" PRIMARY KEY ("id"),
    CONSTRAINT "uq_inventory_valuation_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_inventory_valuation_anchor_user_id_inventory_item_id_id" UNIQUE ("user_id", "inventory_item_id", "id"),
    CONSTRAINT "ck_inventory_valuation_value_price" CHECK (price <> 'NaN'::numeric AND price >= 0),
    CONSTRAINT "ck_inventory_valuation_value_currency" CHECK (currency ~ '^[A-Z]{3}$'),
    CONSTRAINT "ck_inventory_valuation_value_basis_amount" CHECK (basis_amount <> 'NaN'::numeric AND basis_amount >= 0),
    CONSTRAINT "ck_inventory_valuation_value_basis_unit" CHECK (basis_unit IN ('g', 'ml', 'each')),
    CONSTRAINT "ck_inventory_valuation_value_source" CHECK (btrim(source) <> ''),
    CONSTRAINT "ck_inventory_valuation_basis_positive" CHECK (basis_amount > 0)
);
CREATE TABLE "brew"."inventory_transaction" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "inventory_item_id" uuid NOT NULL,
    "operation_id" uuid NOT NULL,
    "line_number" integer NOT NULL,
    "kind" varchar(40) NOT NULL,
    "amount_delta" numeric(18,6) NOT NULL,
    "correction_of_id" uuid,
    "occurred_at" timestamptz,
    "reason" text NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_inventory_transaction" PRIMARY KEY ("id"),
    CONSTRAINT "uq_inventory_transaction_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_inventory_transaction_operation_line" UNIQUE ("user_id", "operation_id", "line_number"),
    CONSTRAINT "uq_inventory_transaction_anchor_user_id_inventory_item_id_id" UNIQUE ("user_id", "inventory_item_id", "id"),
    CONSTRAINT "ck_inventory_transaction_value_line_number" CHECK (line_number >= 0),
    CONSTRAINT "ck_inventory_transaction_value_kind" CHECK (kind IN ('Receipt', 'Purchase', 'BrewUsage', 'ManualAdjustment', 'Waste', 'Correction', 'Return', 'Other')),
    CONSTRAINT "ck_inventory_transaction_value_amount_delta" CHECK (amount_delta <> 'NaN'::numeric),
    CONSTRAINT "ck_inventory_transaction_value_reason" CHECK (btrim(reason) <> ''),
    CONSTRAINT "ck_inventory_transaction_nonzero" CHECK (amount_delta <> 0)
);
CREATE TABLE "brew"."inventory_reservation" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "brew_plan_id" uuid NOT NULL,
    "plan_ingredient_id" uuid NOT NULL,
    "canonical_ingredient_id" uuid,
    "inventory_item_id" uuid,
    "required_amount" numeric(18,6) NOT NULL,
    "required_unit" varchar(40) NOT NULL,
    "fulfilled_amount" numeric(18,6) NOT NULL,
    "reserved_amount" numeric(18,6) NOT NULL,
    "status" varchar(40) NOT NULL,
    "expires_at" timestamptz,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    "plan_revision_id" uuid NOT NULL,
    CONSTRAINT "pk_inventory_reservation" PRIMARY KEY ("id"),
    CONSTRAINT "uq_inventory_reservation_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_inventory_reservation_ingredient" UNIQUE ("user_id", "brew_plan_id", "plan_ingredient_id"),
    CONSTRAINT "ck_inventory_reservation_value_required_amount" CHECK (required_amount <> 'NaN'::numeric AND required_amount >= 0),
    CONSTRAINT "ck_inventory_reservation_value_required_unit" CHECK (required_unit IN ('g', 'ml', 'each')),
    CONSTRAINT "ck_inventory_reservation_value_fulfilled_amount" CHECK (fulfilled_amount <> 'NaN'::numeric AND fulfilled_amount >= 0),
    CONSTRAINT "ck_inventory_reservation_value_reserved_amount" CHECK (reserved_amount <> 'NaN'::numeric AND reserved_amount >= 0),
    CONSTRAINT "ck_inventory_reservation_value_status" CHECK (status IN ('Active', 'Fulfilled', 'Released', 'Cancelled')),
    CONSTRAINT "ck_inventory_reservation_value_concurrency_version" CHECK (concurrency_version >= 1),
    CONSTRAINT "ck_inventory_reservation_identity" CHECK (canonical_ingredient_id IS NOT NULL OR inventory_item_id IS NOT NULL),
    CONSTRAINT "ck_inventory_reservation_accounting" CHECK (fulfilled_amount + reserved_amount <= required_amount),
    CONSTRAINT "ck_inventory_reservation_inactive" CHECK (status = 'Active' OR reserved_amount = 0),
    CONSTRAINT "ck_inventory_reservation_required_count" CHECK (required_unit <> 'each' OR required_amount = trunc(required_amount)),
    CONSTRAINT "ck_inventory_reservation_count" CHECK (required_unit <> 'each' OR (fulfilled_amount = trunc(fulfilled_amount) AND reserved_amount = trunc(reserved_amount))),
    CONSTRAINT "ck_inventory_reservation_positive_quantity" CHECK (required_amount > 0)
);
CREATE TABLE "brew"."reservation_event" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "reservation_id" uuid NOT NULL,
    "operation_id" uuid NOT NULL,
    "reserved_delta" numeric(18,6) NOT NULL,
    "fulfilled_delta" numeric(18,6) NOT NULL,
    "reason" text NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_reservation_event" PRIMARY KEY ("id"),
    CONSTRAINT "uq_reservation_event_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "ck_reservation_event_value_reserved_delta" CHECK (reserved_delta <> 'NaN'::numeric),
    CONSTRAINT "ck_reservation_event_value_fulfilled_delta" CHECK (fulfilled_delta <> 'NaN'::numeric),
    CONSTRAINT "ck_reservation_event_value_reason" CHECK (btrim(reason) <> '')
);
CREATE TABLE "brew"."inventory_mapping_event" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "inventory_item_id" uuid NOT NULL,
    "old_canonical_id" uuid,
    "new_canonical_id" uuid,
    "operation_id" uuid NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_inventory_mapping_event" PRIMARY KEY ("id"),
    CONSTRAINT "uq_inventory_mapping_event_owner" UNIQUE ("user_id", "id")
);
CREATE TABLE "brew"."ingredient_stock_policy" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "canonical_ingredient_id" uuid NOT NULL,
    "mode" varchar(40) NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    CONSTRAINT "pk_ingredient_stock_policy" PRIMARY KEY ("id"),
    CONSTRAINT "uq_ingredient_stock_policy_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_ingredient_stock_policy_ingredient" UNIQUE ("user_id", "canonical_ingredient_id"),
    CONSTRAINT "ck_ingredient_stock_policy_value_mode" CHECK (mode IN ('Tracked', 'AssumedAvailable')),
    CONSTRAINT "ck_ingredient_stock_policy_value_concurrency_version" CHECK (concurrency_version >= 1)
);
CREATE TABLE "brew"."brew_session" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "brew_plan_id" uuid NOT NULL,
    "name" text,
    "status" varchar(40) NOT NULL,
    "started_at" timestamptz NOT NULL,
    "completed_at" timestamptz,
    "cancelled_at" timestamptz,
    "reminders_enabled" boolean DEFAULT true NOT NULL,
    "current_calculation_id" uuid,
    "internal_notes" text,
    "public_notes" text,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    "archived_at" timestamptz,
    "plan_revision_id" uuid NOT NULL,
    CONSTRAINT "pk_brew_session" PRIMARY KEY ("id"),
    CONSTRAINT "uq_brew_session_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_brew_session_one_per_plan" UNIQUE ("user_id", "brew_plan_id"),
    CONSTRAINT "uq_brew_session_anchor_user_id_brew_plan_id_plan_revision_id_id" UNIQUE ("user_id", "brew_plan_id", "plan_revision_id", "id"),
    CONSTRAINT "uq_brew_session_anchor_user_id_brew_plan_id_id" UNIQUE ("user_id", "brew_plan_id", "id"),
    CONSTRAINT "ck_brew_session_value_name" CHECK (btrim(name) <> ''),
    CONSTRAINT "ck_brew_session_value_status" CHECK (status IN ('Brewing', 'Fermenting', 'Packaging', 'Completed', 'Cancelled')),
    CONSTRAINT "ck_brew_session_value_internal_notes" CHECK (btrim(internal_notes) <> ''),
    CONSTRAINT "ck_brew_session_value_public_notes" CHECK (btrim(public_notes) <> ''),
    CONSTRAINT "ck_brew_session_value_concurrency_version" CHECK (concurrency_version >= 1),
    CONSTRAINT "ck_brew_session_terminal_times" CHECK ((status = 'Completed') = (completed_at IS NOT NULL) AND (status = 'Cancelled') = (cancelled_at IS NOT NULL))
);
CREATE TABLE "brew"."brew_session_step" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "brew_session_id" uuid NOT NULL,
    "brew_plan_id" uuid NOT NULL,
    "plan_step_id" uuid,
    "parent_step_id" uuid,
    "kind" varchar(40) NOT NULL,
    "name_snapshot" text NOT NULL,
    "position" integer NOT NULL,
    "status" varchar(40) NOT NULL,
    "estimated_start_at" timestamptz,
    "estimated_end_at" timestamptz,
    "actual_start_at" timestamptz,
    "actual_end_at" timestamptz,
    "confirmed_at" timestamptz,
    "notes" text,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    "plan_revision_id" uuid NOT NULL,
    CONSTRAINT "pk_brew_session_step" PRIMARY KEY ("id"),
    CONSTRAINT "uq_brew_session_step_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_brew_session_step_anchor_user_id_brew_session_id_id" UNIQUE ("user_id", "brew_session_id", "id"),
    CONSTRAINT "ck_brew_session_step_value_kind" CHECK (kind IN ('Action', 'Timed', 'Wait', 'Measurement', 'Heating', 'Fermentation')),
    CONSTRAINT "ck_brew_session_step_value_name_snapshot" CHECK (btrim(name_snapshot) <> ''),
    CONSTRAINT "ck_brew_session_step_value_position" CHECK (position >= 0),
    CONSTRAINT "ck_brew_session_step_value_status" CHECK (status IN ('Pending', 'Active', 'Completed', 'Skipped', 'Cancelled')),
    CONSTRAINT "ck_brew_session_step_value_notes" CHECK (btrim(notes) <> ''),
    CONSTRAINT "ck_brew_session_step_value_concurrency_version" CHECK (concurrency_version >= 1),
    CONSTRAINT "ck_brew_session_step_not_self" CHECK (parent_step_id IS NULL OR parent_step_id <> id)
);
CREATE TABLE "brew"."brew_ingredient_usage" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "brew_session_id" uuid NOT NULL,
    "brew_plan_id" uuid NOT NULL,
    "plan_ingredient_id" uuid,
    "inventory_item_id" uuid,
    "canonical_ingredient_id" uuid,
    "stock_mode" varchar(40) NOT NULL,
    "current_revision_id" uuid,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    "plan_revision_id" uuid NOT NULL,
    CONSTRAINT "pk_brew_ingredient_usage" PRIMARY KEY ("id"),
    CONSTRAINT "uq_brew_ingredient_usage_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_brew_ingredient_usage_anchor_user_id_inventory_item_id_id" UNIQUE ("user_id", "inventory_item_id", "id"),
    CONSTRAINT "uq_brew_ingredient_usage_anchor_user_id_brew_session_id_id" UNIQUE ("user_id", "brew_session_id", "id"),
    CONSTRAINT "ck_brew_ingredient_usage_value_stock_mode" CHECK (stock_mode IN ('Tracked', 'AssumedAvailable')),
    CONSTRAINT "ck_brew_ingredient_usage_value_concurrency_version" CHECK (concurrency_version >= 1),
    CONSTRAINT "ck_brew_ingredient_usage_tracking" CHECK ((stock_mode = 'Tracked') = (inventory_item_id IS NOT NULL))
);
CREATE TABLE "brew"."brew_usage_revision" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "usage_id" uuid NOT NULL,
    "brew_session_id" uuid NOT NULL,
    "revision_number" integer NOT NULL,
    "operation_id" uuid NOT NULL,
    "original_name" text NOT NULL,
    "canonical_at_use_id" uuid,
    "amount" numeric(18,6) NOT NULL,
    "unit" varchar(40) NOT NULL,
    "ingredient_kind" varchar(40),
    "manufacturer_name" text,
    "country_of_origin" text,
    "form" text,
    "crop_year" integer,
    "alpha_acid_percent" numeric(18,6),
    "color_ebc" numeric(18,6),
    "extract_percent" numeric(18,6),
    "extract_basis" varchar(40),
    "moisture_percent" numeric(18,6),
    "concentration_percent" numeric(18,6),
    "concentration_basis" varchar(40),
    "density_g_per_ml" numeric(18,6),
    "grain_state" varchar(40),
    "valuation_id" uuid,
    "occurred_at" timestamptz,
    "is_void" boolean DEFAULT false NOT NULL,
    "notes" text,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_brew_usage_revision" PRIMARY KEY ("id"),
    CONSTRAINT "uq_brew_usage_revision_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_brew_usage_revision_revision" UNIQUE ("user_id", "usage_id", "revision_number"),
    CONSTRAINT "uq_brew_usage_revision_anchor_user_id_usage_id_id" UNIQUE ("user_id", "usage_id", "id"),
    CONSTRAINT "uq_brew_usage_revision_anchor_user_id_brew_session_id_id" UNIQUE ("user_id", "brew_session_id", "id"),
    CONSTRAINT "ck_brew_usage_revision_value_revision_number" CHECK (revision_number >= 1),
    CONSTRAINT "ck_brew_usage_revision_value_original_name" CHECK (btrim(original_name) <> ''),
    CONSTRAINT "ck_brew_usage_revision_value_amount" CHECK (amount <> 'NaN'::numeric AND amount >= 0),
    CONSTRAINT "ck_brew_usage_revision_value_unit" CHECK (unit IN ('g', 'ml', 'each')),
    CONSTRAINT "ck_brew_usage_revision_value_ingredient_kind" CHECK (ingredient_kind IN ('Malt', 'Hop', 'Yeast', 'WaterAddition', 'Adjunct', 'FiningOrProcessingAid', 'Other')),
    CONSTRAINT "ck_brew_usage_revision_value_manufacturer_name" CHECK (btrim(manufacturer_name) <> ''),
    CONSTRAINT "ck_brew_usage_revision_value_country_of_origin" CHECK (btrim(country_of_origin) <> ''),
    CONSTRAINT "ck_brew_usage_revision_value_form" CHECK (btrim(form) <> ''),
    CONSTRAINT "ck_brew_usage_revision_value_crop_year" CHECK (crop_year >= 1900),
    CONSTRAINT "ck_brew_usage_revision_value_alpha_acid_percent" CHECK (alpha_acid_percent <> 'NaN'::numeric AND alpha_acid_percent >= 0 AND alpha_acid_percent <= 100),
    CONSTRAINT "ck_brew_usage_revision_value_color_ebc" CHECK (color_ebc <> 'NaN'::numeric AND color_ebc >= 0),
    CONSTRAINT "ck_brew_usage_revision_value_extract_percent" CHECK (extract_percent <> 'NaN'::numeric AND extract_percent >= 0 AND extract_percent <= 100),
    CONSTRAINT "ck_brew_usage_revision_value_extract_basis" CHECK (extract_basis IN ('AsIs', 'DryBasis', 'Unknown')),
    CONSTRAINT "ck_brew_usage_revision_value_moisture_percent" CHECK (moisture_percent <> 'NaN'::numeric AND moisture_percent >= 0 AND moisture_percent <= 100),
    CONSTRAINT "ck_brew_usage_revision_value_concentration_percent" CHECK (concentration_percent <> 'NaN'::numeric AND concentration_percent >= 0 AND concentration_percent <= 100),
    CONSTRAINT "ck_brew_usage_revision_value_concentration_basis" CHECK (concentration_basis IN ('MassFraction', 'VolumeFraction', 'Unknown')),
    CONSTRAINT "ck_brew_usage_revision_value_density_g_per_ml" CHECK (density_g_per_ml <> 'NaN'::numeric AND density_g_per_ml >= 0),
    CONSTRAINT "ck_brew_usage_revision_value_grain_state" CHECK (grain_state IN ('Whole', 'Milled')),
    CONSTRAINT "ck_brew_usage_revision_value_notes" CHECK (btrim(notes) <> ''),
    CONSTRAINT "ck_brew_usage_revision_amount_void" CHECK ((is_void AND amount = 0) OR (NOT is_void AND amount > 0)),
    CONSTRAINT "ck_brew_usage_revision_count" CHECK (unit <> 'each' OR amount = trunc(amount)),
    CONSTRAINT "ck_brew_usage_revision_density_positive" CHECK (density_g_per_ml IS NULL OR density_g_per_ml > 0),
    CONSTRAINT "ck_brew_usage_revision_extract_basis" CHECK (extract_percent IS NULL OR extract_basis IS NOT NULL),
    CONSTRAINT "ck_brew_usage_revision_concentration_basis" CHECK (concentration_percent IS NULL OR concentration_basis IS NOT NULL)
);
CREATE TABLE "brew"."usage_ledger_allocation" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "usage_id" uuid NOT NULL,
    "inventory_item_id" uuid NOT NULL,
    "transaction_id" uuid NOT NULL,
    "operation_id" uuid NOT NULL,
    "line_number" integer NOT NULL,
    "consumed_delta" numeric(18,6) NOT NULL,
    "kind" varchar(40) NOT NULL,
    "reverses_id" uuid,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_usage_ledger_allocation" PRIMARY KEY ("id"),
    CONSTRAINT "uq_usage_ledger_allocation_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_usage_ledger_allocation_operation_line" UNIQUE ("user_id", "operation_id", "line_number"),
    CONSTRAINT "uq_usage_ledger_allocation_anchor_user_id_inventory_item_id_id" UNIQUE ("user_id", "inventory_item_id", "id"),
    CONSTRAINT "ck_usage_ledger_allocation_value_line_number" CHECK (line_number >= 0),
    CONSTRAINT "ck_usage_ledger_allocation_value_consumed_delta" CHECK (consumed_delta <> 'NaN'::numeric),
    CONSTRAINT "ck_usage_ledger_allocation_value_kind" CHECK (kind IN ('StockEffect', 'Associate', 'ReverseAssociation')),
    CONSTRAINT "ck_usage_ledger_allocation_nonzero" CHECK (consumed_delta <> 0),
    CONSTRAINT "ck_usage_ledger_allocation_reversal" CHECK ((kind = 'ReverseAssociation') = (reverses_id IS NOT NULL))
);
CREATE TABLE "brew"."brew_measurement" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "brew_session_id" uuid NOT NULL,
    "kind" varchar(40) NOT NULL,
    "current_revision_id" uuid,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    CONSTRAINT "pk_brew_measurement" PRIMARY KEY ("id"),
    CONSTRAINT "uq_brew_measurement_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_brew_measurement_anchor_user_id_brew_session_id_id" UNIQUE ("user_id", "brew_session_id", "id"),
    CONSTRAINT "ck_brew_measurement_value_kind" CHECK (kind IN ('Density', 'PH', 'Temperature', 'Volume', 'Other')),
    CONSTRAINT "ck_brew_measurement_value_concurrency_version" CHECK (concurrency_version >= 1)
);
CREATE TABLE "brew"."measurement_revision" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "measurement_id" uuid NOT NULL,
    "brew_session_id" uuid NOT NULL,
    "revision_number" integer NOT NULL,
    "operation_id" uuid NOT NULL,
    "raw_value" numeric(28,12) NOT NULL,
    "raw_unit" text NOT NULL,
    "stage" varchar(40) DEFAULT 'Unknown' NOT NULL,
    "step_id" uuid,
    "method" varchar(40) NOT NULL,
    "device_id" uuid,
    "device_name_snapshot" text,
    "temperature_c" numeric(18,6),
    "observed_on" date NOT NULL,
    "observed_at" timestamptz,
    "observed_time_zone" text NOT NULL,
    "time_precision" varchar(40) NOT NULL,
    "fermentation_context" varchar(40) NOT NULL,
    "instrument_offset" numeric(18,6),
    "instrument_offset_unit" text,
    "calibration_temperature_c" numeric(18,6),
    "wort_correction_factor" numeric(18,6),
    "is_void" boolean DEFAULT false NOT NULL,
    "notes" text,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_measurement_revision" PRIMARY KEY ("id"),
    CONSTRAINT "uq_measurement_revision_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_measurement_revision_revision" UNIQUE ("user_id", "measurement_id", "revision_number"),
    CONSTRAINT "uq_measurement_revision_anchor_user_id_measurement_id_id" UNIQUE ("user_id", "measurement_id", "id"),
    CONSTRAINT "uq_measurement_revision_anchor_user_id_brew_session_id_id" UNIQUE ("user_id", "brew_session_id", "id"),
    CONSTRAINT "ck_measurement_revision_value_revision_number" CHECK (revision_number >= 1),
    CONSTRAINT "ck_measurement_revision_value_raw_value" CHECK (raw_value <> 'NaN'::numeric),
    CONSTRAINT "ck_measurement_revision_value_raw_unit" CHECK (btrim(raw_unit) <> ''),
    CONSTRAINT "ck_measurement_revision_value_stage" CHECK (stage IN ('Mash', 'PreBoil', 'Boil', 'PostBoil', 'IntoFermenter', 'Fermentation', 'Packaging', 'Other', 'Unknown')),
    CONSTRAINT "ck_measurement_revision_value_method" CHECK (method IN ('Hydrometer', 'Refractometer', 'PhMeter', 'Thermometer', 'Volumetric', 'Other', 'Unknown')),
    CONSTRAINT "ck_measurement_revision_value_device_name_snapshot" CHECK (btrim(device_name_snapshot) <> ''),
    CONSTRAINT "ck_measurement_revision_value_temperature_c" CHECK (temperature_c <> 'NaN'::numeric AND temperature_c >= -273.15),
    CONSTRAINT "ck_measurement_revision_value_observed_time_zone" CHECK (btrim(observed_time_zone) <> ''),
    CONSTRAINT "ck_measurement_revision_value_time_precision" CHECK (time_precision IN ('Date', 'Instant')),
    CONSTRAINT "ck_measurement_revision_value_fermentation_context" CHECK (fermentation_context IN ('BeforeAlcohol', 'AlcoholPresent', 'Unknown')),
    CONSTRAINT "ck_measurement_revision_value_instrument_offset" CHECK (instrument_offset <> 'NaN'::numeric),
    CONSTRAINT "ck_measurement_revision_value_instrument_offset_unit" CHECK (btrim(instrument_offset_unit) <> ''),
    CONSTRAINT "ck_measurement_revision_value_calibration_temperature_c" CHECK (calibration_temperature_c <> 'NaN'::numeric AND calibration_temperature_c >= -273.15),
    CONSTRAINT "ck_measurement_revision_value_wort_correction_factor" CHECK (wort_correction_factor <> 'NaN'::numeric AND wort_correction_factor >= 0),
    CONSTRAINT "ck_measurement_revision_value_notes" CHECK (btrim(notes) <> ''),
    CONSTRAINT "ck_measurement_revision_precision" CHECK ((time_precision = 'Instant') = (observed_at IS NOT NULL))
);
CREATE TABLE "brew"."measurement_correction" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "measurement_revision_id" uuid NOT NULL,
    "brew_session_id" uuid NOT NULL,
    "original_extract_revision_id" uuid,
    "formula_key" text NOT NULL,
    "formula_version" text NOT NULL,
    "corrected_value" numeric(28,12),
    "corrected_unit" text,
    "original_extract_brix" numeric(18,6),
    "state" varchar(40) NOT NULL,
    "unavailable_reason" text,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_measurement_correction" PRIMARY KEY ("id"),
    CONSTRAINT "uq_measurement_correction_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_measurement_correction_anchor_user_id_measureme_e1d9f97a357c" UNIQUE ("user_id", "measurement_revision_id", "id"),
    CONSTRAINT "ck_measurement_correction_value_formula_key" CHECK (btrim(formula_key) <> ''),
    CONSTRAINT "ck_measurement_correction_value_formula_version" CHECK (btrim(formula_version) <> ''),
    CONSTRAINT "ck_measurement_correction_value_corrected_value" CHECK (corrected_value <> 'NaN'::numeric),
    CONSTRAINT "ck_measurement_correction_value_corrected_unit" CHECK (btrim(corrected_unit) <> ''),
    CONSTRAINT "ck_measurement_correction_value_original_extract_brix" CHECK (original_extract_brix <> 'NaN'::numeric AND original_extract_brix >= 0 AND original_extract_brix <= 100),
    CONSTRAINT "ck_measurement_correction_value_state" CHECK (state IN ('Calculated', 'Unavailable')),
    CONSTRAINT "ck_measurement_correction_value_unavailable_reason" CHECK (btrim(unavailable_reason) <> ''),
    CONSTRAINT "ck_measurement_correction_result" CHECK ((state = 'Calculated' AND corrected_value IS NOT NULL AND corrected_unit IS NOT NULL AND unavailable_reason IS NULL) OR (state = 'Unavailable' AND corrected_value IS NULL AND corrected_unit IS NULL AND unavailable_reason IS NOT NULL))
);
CREATE TABLE "brew"."brew_measurement_selection" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "brew_session_id" uuid NOT NULL,
    "role" varchar(40) NOT NULL,
    "measurement_id" uuid NOT NULL,
    "operation_id" uuid NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    CONSTRAINT "pk_brew_measurement_selection" PRIMARY KEY ("id"),
    CONSTRAINT "uq_brew_measurement_selection_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_brew_measurement_selection_role" UNIQUE ("user_id", "brew_session_id", "role"),
    CONSTRAINT "ck_brew_measurement_selection_value_role" CHECK (role IN ('OG', 'FG', 'PreBoilVolume', 'PostBoilVolume', 'IntoFermenterVolume', 'PackagedVolume')),
    CONSTRAINT "ck_brew_measurement_selection_value_concurrency_version" CHECK (concurrency_version >= 1)
);
CREATE TABLE "brew"."brew_calculation" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "brew_plan_id" uuid NOT NULL,
    "brew_session_id" uuid,
    "scope" varchar(40) NOT NULL,
    "plan_version" bigint NOT NULL,
    "session_version" bigint,
    "calculation_policy_id" uuid,
    "engine_version" text NOT NULL,
    "ibu_method" text,
    "ibu_formula_version" text,
    "abv_method" text,
    "abv_formula_version" text,
    "effective_efficiency_percent" numeric(18,6),
    "effective_efficiency_basis" varchar(40),
    "efficiency_source" varchar(40) NOT NULL,
    "pre_boil_ml" numeric(18,6),
    "post_boil_ml" numeric(18,6),
    "into_fermenter_ml" numeric(18,6),
    "packaged_ml" numeric(18,6),
    "predicted_into_fermenter_ml" numeric(18,6),
    "ibu" numeric(18,6),
    "color_ebc" numeric(18,6),
    "og_brix" numeric(18,6),
    "fg_brix" numeric(18,6),
    "abv_percent" numeric(18,6),
    "missing_input_codes" text[] DEFAULT '{}'::text[] NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "plan_revision_id" uuid NOT NULL,
    CONSTRAINT "pk_brew_calculation" PRIMARY KEY ("id"),
    CONSTRAINT "uq_brew_calculation_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_brew_calculation_anchor_user_id_brew_plan_id_pl_f3f29695167c" UNIQUE ("user_id", "brew_plan_id", "plan_revision_id", "id"),
    CONSTRAINT "uq_brew_calculation_anchor_user_id_brew_session_id_id" UNIQUE ("user_id", "brew_session_id", "id"),
    CONSTRAINT "ck_brew_calculation_value_scope" CHECK (scope IN ('Plan', 'ActualForecast', 'ActualResult')),
    CONSTRAINT "ck_brew_calculation_value_plan_version" CHECK (plan_version >= 1),
    CONSTRAINT "ck_brew_calculation_value_session_version" CHECK (session_version >= 1),
    CONSTRAINT "ck_brew_calculation_value_engine_version" CHECK (btrim(engine_version) <> ''),
    CONSTRAINT "ck_brew_calculation_value_ibu_method" CHECK (btrim(ibu_method) <> ''),
    CONSTRAINT "ck_brew_calculation_value_ibu_formula_version" CHECK (btrim(ibu_formula_version) <> ''),
    CONSTRAINT "ck_brew_calculation_value_abv_method" CHECK (btrim(abv_method) <> ''),
    CONSTRAINT "ck_brew_calculation_value_abv_formula_version" CHECK (btrim(abv_formula_version) <> ''),
    CONSTRAINT "ck_brew_calculation_value_effective_efficiency_percent" CHECK (effective_efficiency_percent <> 'NaN'::numeric AND effective_efficiency_percent >= 0 AND effective_efficiency_percent <= 100),
    CONSTRAINT "ck_brew_calculation_value_effective_efficiency_basis" CHECK (effective_efficiency_basis IN ('MashExtraction', 'IntoFermenter')),
    CONSTRAINT "ck_brew_calculation_value_efficiency_source" CHECK (efficiency_source IN ('Policy', 'Explicit', 'ObservedCurrent', 'Unknown')),
    CONSTRAINT "ck_brew_calculation_value_pre_boil_ml" CHECK (pre_boil_ml <> 'NaN'::numeric AND pre_boil_ml >= 0),
    CONSTRAINT "ck_brew_calculation_value_post_boil_ml" CHECK (post_boil_ml <> 'NaN'::numeric AND post_boil_ml >= 0),
    CONSTRAINT "ck_brew_calculation_value_into_fermenter_ml" CHECK (into_fermenter_ml <> 'NaN'::numeric AND into_fermenter_ml >= 0),
    CONSTRAINT "ck_brew_calculation_value_packaged_ml" CHECK (packaged_ml <> 'NaN'::numeric AND packaged_ml >= 0),
    CONSTRAINT "ck_brew_calculation_value_predicted_into_fermenter_ml" CHECK (predicted_into_fermenter_ml <> 'NaN'::numeric AND predicted_into_fermenter_ml >= 0),
    CONSTRAINT "ck_brew_calculation_value_ibu" CHECK (ibu <> 'NaN'::numeric AND ibu >= 0),
    CONSTRAINT "ck_brew_calculation_value_color_ebc" CHECK (color_ebc <> 'NaN'::numeric AND color_ebc >= 0),
    CONSTRAINT "ck_brew_calculation_value_og_brix" CHECK (og_brix <> 'NaN'::numeric AND og_brix >= 0 AND og_brix <= 100),
    CONSTRAINT "ck_brew_calculation_value_fg_brix" CHECK (fg_brix <> 'NaN'::numeric AND fg_brix <= 100),
    CONSTRAINT "ck_brew_calculation_value_abv_percent" CHECK (abv_percent <> 'NaN'::numeric AND abv_percent >= 0 AND abv_percent <= 100),
    CONSTRAINT "ck_brew_calculation_scope" CHECK ((scope = 'Plan') = (brew_session_id IS NULL) AND (brew_session_id IS NULL) = (session_version IS NULL)),
    CONSTRAINT "ck_brew_calculation_effective_efficiency" CHECK ((effective_efficiency_percent IS NULL) = (effective_efficiency_basis IS NULL) AND (efficiency_source = 'Unknown') = (effective_efficiency_percent IS NULL))
);
CREATE TABLE "brew"."calculation_usage_input" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "calculation_id" uuid NOT NULL,
    "brew_session_id" uuid NOT NULL,
    "usage_revision_id" uuid NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "canonical_at_calculation_id" uuid,
    "ingredient_reference_id" uuid,
    "effective_extract_as_is_percent" numeric(18,6),
    "effective_extract_as_is_percent_source" varchar(40) NOT NULL,
    "effective_alpha_acid_percent" numeric(18,6),
    "effective_alpha_acid_percent_source" varchar(40) NOT NULL,
    "effective_color_ebc" numeric(18,6),
    "effective_color_ebc_source" varchar(40) NOT NULL,
    CONSTRAINT "pk_calculation_usage_input" PRIMARY KEY ("id"),
    CONSTRAINT "uq_calculation_usage_input_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_calculation_usage_input_input" UNIQUE ("user_id", "calculation_id", "usage_revision_id"),
    CONSTRAINT "ck_calculation_usage_input_value_effective_extract_59d998cf1e76" CHECK (effective_extract_as_is_percent <> 'NaN'::numeric AND effective_extract_as_is_percent >= 0 AND effective_extract_as_is_percent <= 100),
    CONSTRAINT "ck_calculation_usage_input_value_effective_extract_02fd3e620289" CHECK (effective_extract_as_is_percent_source IN ('Snapshot', 'Reference', 'Unknown')),
    CONSTRAINT "ck_calculation_usage_input_effective_extract_as_is_521792a8175d" CHECK ((effective_extract_as_is_percent_source = 'Unknown') = (effective_extract_as_is_percent IS NULL)),
    CONSTRAINT "ck_calculation_usage_input_value_effective_alpha_acid_percent" CHECK (effective_alpha_acid_percent <> 'NaN'::numeric AND effective_alpha_acid_percent >= 0 AND effective_alpha_acid_percent <= 100),
    CONSTRAINT "ck_calculation_usage_input_value_effective_alpha_a_f2d89e78ccf4" CHECK (effective_alpha_acid_percent_source IN ('Snapshot', 'Unknown')),
    CONSTRAINT "ck_calculation_usage_input_effective_alpha_acid_percent_known" CHECK ((effective_alpha_acid_percent_source = 'Unknown') = (effective_alpha_acid_percent IS NULL)),
    CONSTRAINT "ck_calculation_usage_input_value_effective_color_ebc" CHECK (effective_color_ebc <> 'NaN'::numeric AND effective_color_ebc >= 0),
    CONSTRAINT "ck_calculation_usage_input_value_effective_color_ebc_source" CHECK (effective_color_ebc_source IN ('Snapshot', 'Reference', 'Unknown')),
    CONSTRAINT "ck_calculation_usage_input_effective_color_ebc_known" CHECK ((effective_color_ebc_source = 'Unknown') = (effective_color_ebc IS NULL))
);
CREATE TABLE "brew"."calculation_measurement_input" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "calculation_id" uuid NOT NULL,
    "brew_session_id" uuid NOT NULL,
    "measurement_revision_id" uuid NOT NULL,
    "correction_id" uuid,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_calculation_measurement_input" PRIMARY KEY ("id"),
    CONSTRAINT "uq_calculation_measurement_input_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_calculation_measurement_input_input" UNIQUE ("user_id", "calculation_id", "measurement_revision_id")
);
CREATE TABLE "brew"."brew_event" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "brew_session_id" uuid NOT NULL,
    "operation_id" uuid NOT NULL,
    "kind" text NOT NULL,
    "occurred_at" timestamptz,
    "description" text NOT NULL,
    "step_id" uuid,
    "usage_id" uuid,
    "measurement_id" uuid,
    "metadata" jsonb,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_brew_event" PRIMARY KEY ("id"),
    CONSTRAINT "uq_brew_event_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_brew_event_anchor_user_id_brew_session_id_id" UNIQUE ("user_id", "brew_session_id", "id"),
    CONSTRAINT "ck_brew_event_value_kind" CHECK (btrim(kind) <> ''),
    CONSTRAINT "ck_brew_event_value_description" CHECK (btrim(description) <> '')
);
CREATE TABLE "brew"."brew_equipment_use" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "brew_session_id" uuid NOT NULL,
    "brew_plan_id" uuid NOT NULL,
    "plan_equipment_id" uuid,
    "equipment_id" uuid NOT NULL,
    "role" text NOT NULL,
    "name_snapshot" text NOT NULL,
    "capacity_ml" numeric(18,6),
    "watts" integer,
    "started_at" timestamptz NOT NULL,
    "ended_at" timestamptz,
    "end_event_id" uuid,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    "plan_revision_id" uuid NOT NULL,
    CONSTRAINT "pk_brew_equipment_use" PRIMARY KEY ("id"),
    CONSTRAINT "uq_brew_equipment_use_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "ck_brew_equipment_use_value_role" CHECK (btrim(role) <> ''),
    CONSTRAINT "ck_brew_equipment_use_value_name_snapshot" CHECK (btrim(name_snapshot) <> ''),
    CONSTRAINT "ck_brew_equipment_use_value_capacity_ml" CHECK (capacity_ml <> 'NaN'::numeric AND capacity_ml >= 0),
    CONSTRAINT "ck_brew_equipment_use_value_watts" CHECK (watts >= 1),
    CONSTRAINT "ck_brew_equipment_use_value_concurrency_version" CHECK (concurrency_version >= 1),
    CONSTRAINT "ck_brew_equipment_use_end" CHECK ((ended_at IS NULL) = (end_event_id IS NULL) AND (ended_at IS NULL OR ended_at >= started_at))
);
CREATE TABLE "brew"."packaging_entry" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "brew_session_id" uuid NOT NULL,
    "container_kind" text NOT NULL,
    "filled_count" integer NOT NULL,
    "nominal_volume_ml" numeric(18,6) NOT NULL,
    "packaged_on" date NOT NULL,
    "operation_id" uuid NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_packaging_entry" PRIMARY KEY ("id"),
    CONSTRAINT "uq_packaging_entry_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "ck_packaging_entry_value_container_kind" CHECK (btrim(container_kind) <> ''),
    CONSTRAINT "ck_packaging_entry_value_filled_count" CHECK (filled_count >= 1),
    CONSTRAINT "ck_packaging_entry_value_nominal_volume_ml" CHECK (nominal_volume_ml <> 'NaN'::numeric AND nominal_volume_ml >= 0),
    CONSTRAINT "ck_packaging_entry_positive_quantity" CHECK (nominal_volume_ml > 0)
);
CREATE TABLE "brew"."telegram_inbox" (
    "id" uuid NOT NULL,
    "bot_key" text NOT NULL,
    "update_id" bigint NOT NULL,
    "telegram_user_id" bigint,
    "verified_user_id" uuid,
    "chat_id" bigint,
    "status" varchar(40) NOT NULL,
    "raw_update" jsonb,
    "lease_until" timestamptz,
    "lease_owner" uuid,
    "attempts" integer DEFAULT 0 NOT NULL,
    "error_code" text,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    CONSTRAINT "pk_telegram_inbox" PRIMARY KEY ("id"),
    CONSTRAINT "uq_telegram_inbox_delivery" UNIQUE ("bot_key", "update_id"),
    CONSTRAINT "ck_telegram_inbox_value_bot_key" CHECK (btrim(bot_key) <> ''),
    CONSTRAINT "ck_telegram_inbox_value_status" CHECK (status IN ('Received', 'Claimed', 'Processed', 'Rejected', 'Failed')),
    CONSTRAINT "ck_telegram_inbox_value_attempts" CHECK (attempts >= 0),
    CONSTRAINT "ck_telegram_inbox_value_error_code" CHECK (btrim(error_code) <> ''),
    CONSTRAINT "ck_telegram_inbox_value_concurrency_version" CHECK (concurrency_version >= 1)
);
CREATE TABLE "brew"."conversation" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "identity_id" uuid NOT NULL,
    "title" text,
    "active_plan_id" uuid,
    "active_session_id" uuid,
    "summary" text,
    "summary_as_of" timestamptz,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    "archived_at" timestamptz,
    CONSTRAINT "pk_conversation" PRIMARY KEY ("id"),
    CONSTRAINT "uq_conversation_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "ck_conversation_value_title" CHECK (btrim(title) <> ''),
    CONSTRAINT "ck_conversation_value_summary" CHECK (btrim(summary) <> ''),
    CONSTRAINT "ck_conversation_value_concurrency_version" CHECK (concurrency_version >= 1)
);
CREATE TABLE "brew"."conversation_message" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "conversation_id" uuid NOT NULL,
    "inbox_id" uuid,
    "role" varchar(40) NOT NULL,
    "kind" varchar(40) NOT NULL,
    "text" text NOT NULL,
    "raw_transcript" text,
    "raw_transcript_expires_at" timestamptz,
    "bot_key" text,
    "chat_id" bigint,
    "telegram_message_id" bigint,
    "brew_plan_id" uuid,
    "brew_session_id" uuid,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_conversation_message" PRIMARY KEY ("id"),
    CONSTRAINT "uq_conversation_message_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "ck_conversation_message_value_role" CHECK (role IN ('User', 'Assistant', 'System', 'Tool')),
    CONSTRAINT "ck_conversation_message_value_kind" CHECK (kind IN ('Text', 'VoiceTranscript', 'ToolResult')),
    CONSTRAINT "ck_conversation_message_value_text" CHECK (btrim(text) <> ''),
    CONSTRAINT "ck_conversation_message_value_raw_transcript" CHECK (btrim(raw_transcript) <> ''),
    CONSTRAINT "ck_conversation_message_value_bot_key" CHECK (btrim(bot_key) <> ''),
    CONSTRAINT "ck_conversation_message_telegram_tuple" CHECK (num_nonnulls(bot_key, chat_id, telegram_message_id) IN (0, 3))
);
CREATE TABLE "brew"."tool_execution" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "conversation_id" uuid,
    "message_id" uuid,
    "operation_id" uuid,
    "tool_name" text NOT NULL,
    "arguments" jsonb,
    "result" jsonb,
    "status" varchar(40) NOT NULL,
    "started_at" timestamptz NOT NULL,
    "finished_at" timestamptz,
    "error_code" text,
    "expires_at" timestamptz NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    CONSTRAINT "pk_tool_execution" PRIMARY KEY ("id"),
    CONSTRAINT "uq_tool_execution_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "ck_tool_execution_value_tool_name" CHECK (btrim(tool_name) <> ''),
    CONSTRAINT "ck_tool_execution_value_status" CHECK (status IN ('Started', 'Succeeded', 'Failed')),
    CONSTRAINT "ck_tool_execution_value_error_code" CHECK (btrim(error_code) <> ''),
    CONSTRAINT "ck_tool_execution_value_concurrency_version" CHECK (concurrency_version >= 1)
);
CREATE TABLE "brew"."notification" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "kind" varchar(40) NOT NULL,
    "brew_plan_id" uuid,
    "brew_session_id" uuid,
    "step_id" uuid,
    "deduplication_key" text NOT NULL,
    "planned_at" timestamptz NOT NULL,
    "basis_actual_start_at" timestamptz,
    "delay_seconds" integer,
    "schedule_generation" integer DEFAULT 1 NOT NULL,
    "repeat_seconds" integer,
    "status" varchar(40) NOT NULL,
    "acknowledged_at" timestamptz,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    CONSTRAINT "pk_notification" PRIMARY KEY ("id"),
    CONSTRAINT "uq_notification_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_notification_logical" UNIQUE ("user_id", "deduplication_key", "schedule_generation"),
    CONSTRAINT "ck_notification_value_kind" CHECK (kind IN ('StepDue', 'MashPh', 'PlanOverdue', 'Custom')),
    CONSTRAINT "ck_notification_value_deduplication_key" CHECK (btrim(deduplication_key) <> ''),
    CONSTRAINT "ck_notification_value_delay_seconds" CHECK (delay_seconds >= 0),
    CONSTRAINT "ck_notification_value_schedule_generation" CHECK (schedule_generation >= 1),
    CONSTRAINT "ck_notification_value_repeat_seconds" CHECK (repeat_seconds >= 1),
    CONSTRAINT "ck_notification_value_status" CHECK (status IN ('Pending', 'Sent', 'Acknowledged', 'Failed', 'Superseded', 'Cancelled')),
    CONSTRAINT "ck_notification_value_concurrency_version" CHECK (concurrency_version >= 1),
    CONSTRAINT "ck_notification_mash_ph_delay" CHECK (kind <> 'MashPh' OR (basis_actual_start_at IS NOT NULL AND step_id IS NOT NULL AND delay_seconds IS NOT NULL AND delay_seconds BETWEEN 600 AND 1200)),
    CONSTRAINT "ck_notification_step_session" CHECK (step_id IS NULL OR brew_session_id IS NOT NULL),
    CONSTRAINT "ck_notification_session_plan" CHECK (brew_session_id IS NULL OR brew_plan_id IS NOT NULL)
);
CREATE TABLE "brew"."notification_delivery" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "identity_id" uuid NOT NULL,
    "delivery_key" text NOT NULL,
    "kind" varchar(40) NOT NULL,
    "body" text NOT NULL,
    "status" varchar(40) NOT NULL,
    "not_before" timestamptz NOT NULL,
    "sent_at" timestamptz,
    "telegram_message_id" bigint,
    "lease_until" timestamptz,
    "lease_owner" uuid,
    "attempts" integer DEFAULT 0 NOT NULL,
    "error_code" text,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    CONSTRAINT "pk_notification_delivery" PRIMARY KEY ("id"),
    CONSTRAINT "uq_notification_delivery_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_notification_delivery_logical" UNIQUE ("user_id", "delivery_key"),
    CONSTRAINT "ck_notification_delivery_value_delivery_key" CHECK (btrim(delivery_key) <> ''),
    CONSTRAINT "ck_notification_delivery_value_kind" CHECK (kind IN ('Single', 'CatchUp')),
    CONSTRAINT "ck_notification_delivery_value_body" CHECK (btrim(body) <> ''),
    CONSTRAINT "ck_notification_delivery_value_status" CHECK (status IN ('Pending', 'InFlight', 'Retry', 'Sent', 'Failed', 'Cancelled')),
    CONSTRAINT "ck_notification_delivery_value_attempts" CHECK (attempts >= 0),
    CONSTRAINT "ck_notification_delivery_value_error_code" CHECK (btrim(error_code) <> ''),
    CONSTRAINT "ck_notification_delivery_value_concurrency_version" CHECK (concurrency_version >= 1)
);
CREATE TABLE "brew"."notification_delivery_item" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "delivery_id" uuid NOT NULL,
    "notification_id" uuid NOT NULL,
    "position" integer NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_notification_delivery_item" PRIMARY KEY ("id"),
    CONSTRAINT "uq_notification_delivery_item_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_notification_delivery_item_pair" UNIQUE ("user_id", "delivery_id", "notification_id"),
    CONSTRAINT "ck_notification_delivery_item_value_position" CHECK (position >= 0)
);
CREATE TABLE "brew"."store" (
    "id" uuid NOT NULL,
    "key" text NOT NULL,
    "name" text NOT NULL,
    "base_url" text NOT NULL,
    "default_currency" char(3) NOT NULL,
    "region" text,
    "is_active" boolean DEFAULT true NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    "archived_at" timestamptz,
    CONSTRAINT "pk_store" PRIMARY KEY ("id"),
    CONSTRAINT "uq_store_key" UNIQUE ("key"),
    CONSTRAINT "ck_store_value_key" CHECK (btrim(key) <> ''),
    CONSTRAINT "ck_store_value_name" CHECK (btrim(name) <> ''),
    CONSTRAINT "ck_store_value_base_url" CHECK (btrim(base_url) <> ''),
    CONSTRAINT "ck_store_value_default_currency" CHECK (default_currency ~ '^[A-Z]{3}$'),
    CONSTRAINT "ck_store_value_region" CHECK (btrim(region) <> ''),
    CONSTRAINT "ck_store_value_concurrency_version" CHECK (concurrency_version >= 1)
);
CREATE TABLE "brew"."store_offer" (
    "id" uuid NOT NULL,
    "store_id" uuid NOT NULL,
    "canonical_ingredient_id" uuid,
    "source_key" text,
    "original_name" text NOT NULL,
    "url" text NOT NULL,
    "package_amount" numeric(18,6) NOT NULL,
    "package_unit" varchar(40) NOT NULL,
    "ingredient_kind" varchar(40),
    "manufacturer_name" text,
    "country_of_origin" text,
    "form" text,
    "crop_year" integer,
    "alpha_acid_percent" numeric(18,6),
    "color_ebc" numeric(18,6),
    "extract_percent" numeric(18,6),
    "extract_basis" varchar(40),
    "moisture_percent" numeric(18,6),
    "concentration_percent" numeric(18,6),
    "concentration_basis" varchar(40),
    "density_g_per_ml" numeric(18,6),
    "grain_state" varchar(40),
    "regular_price" numeric(18,4),
    "current_price" numeric(18,4),
    "price_whole" numeric(18,4),
    "price_milled" numeric(18,4),
    "currency" char(3) NOT NULL,
    "in_stock" boolean NOT NULL,
    "mapping_status" varchar(40) NOT NULL,
    "mapping_confirmed" boolean DEFAULT false NOT NULL,
    "last_seen_at" timestamptz,
    "last_successful_update_at" timestamptz,
    "missing_since" timestamptz,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    "archived_at" timestamptz,
    CONSTRAINT "pk_store_offer" PRIMARY KEY ("id"),
    CONSTRAINT "ck_store_offer_value_source_key" CHECK (btrim(source_key) <> ''),
    CONSTRAINT "ck_store_offer_value_original_name" CHECK (btrim(original_name) <> ''),
    CONSTRAINT "ck_store_offer_value_url" CHECK (btrim(url) <> ''),
    CONSTRAINT "ck_store_offer_value_package_amount" CHECK (package_amount <> 'NaN'::numeric AND package_amount >= 0),
    CONSTRAINT "ck_store_offer_value_package_unit" CHECK (package_unit IN ('g', 'ml', 'each')),
    CONSTRAINT "ck_store_offer_value_ingredient_kind" CHECK (ingredient_kind IN ('Malt', 'Hop', 'Yeast', 'WaterAddition', 'Adjunct', 'FiningOrProcessingAid', 'Other')),
    CONSTRAINT "ck_store_offer_value_manufacturer_name" CHECK (btrim(manufacturer_name) <> ''),
    CONSTRAINT "ck_store_offer_value_country_of_origin" CHECK (btrim(country_of_origin) <> ''),
    CONSTRAINT "ck_store_offer_value_form" CHECK (btrim(form) <> ''),
    CONSTRAINT "ck_store_offer_value_crop_year" CHECK (crop_year >= 1900),
    CONSTRAINT "ck_store_offer_value_alpha_acid_percent" CHECK (alpha_acid_percent <> 'NaN'::numeric AND alpha_acid_percent >= 0 AND alpha_acid_percent <= 100),
    CONSTRAINT "ck_store_offer_value_color_ebc" CHECK (color_ebc <> 'NaN'::numeric AND color_ebc >= 0),
    CONSTRAINT "ck_store_offer_value_extract_percent" CHECK (extract_percent <> 'NaN'::numeric AND extract_percent >= 0 AND extract_percent <= 100),
    CONSTRAINT "ck_store_offer_value_extract_basis" CHECK (extract_basis IN ('AsIs', 'DryBasis', 'Unknown')),
    CONSTRAINT "ck_store_offer_value_moisture_percent" CHECK (moisture_percent <> 'NaN'::numeric AND moisture_percent >= 0 AND moisture_percent <= 100),
    CONSTRAINT "ck_store_offer_value_concentration_percent" CHECK (concentration_percent <> 'NaN'::numeric AND concentration_percent >= 0 AND concentration_percent <= 100),
    CONSTRAINT "ck_store_offer_value_concentration_basis" CHECK (concentration_basis IN ('MassFraction', 'VolumeFraction', 'Unknown')),
    CONSTRAINT "ck_store_offer_value_density_g_per_ml" CHECK (density_g_per_ml <> 'NaN'::numeric AND density_g_per_ml >= 0),
    CONSTRAINT "ck_store_offer_value_grain_state" CHECK (grain_state IN ('Whole', 'Milled')),
    CONSTRAINT "ck_store_offer_value_regular_price" CHECK (regular_price <> 'NaN'::numeric AND regular_price >= 0),
    CONSTRAINT "ck_store_offer_value_current_price" CHECK (current_price <> 'NaN'::numeric AND current_price >= 0),
    CONSTRAINT "ck_store_offer_value_price_whole" CHECK (price_whole <> 'NaN'::numeric AND price_whole >= 0),
    CONSTRAINT "ck_store_offer_value_price_milled" CHECK (price_milled <> 'NaN'::numeric AND price_milled >= 0),
    CONSTRAINT "ck_store_offer_value_currency" CHECK (currency ~ '^[A-Z]{3}$'),
    CONSTRAINT "ck_store_offer_value_mapping_status" CHECK (mapping_status IN ('Mapped', 'NeedsReview', 'Unmapped')),
    CONSTRAINT "ck_store_offer_value_concurrency_version" CHECK (concurrency_version >= 1),
    CONSTRAINT "ck_store_offer_mapping" CHECK ((mapping_status <> 'Mapped' OR canonical_ingredient_id IS NOT NULL) AND (mapping_status <> 'Unmapped' OR canonical_ingredient_id IS NULL) AND (NOT mapping_confirmed OR mapping_status = 'Mapped')),
    CONSTRAINT "ck_store_offer_package_count" CHECK (package_unit <> 'each' OR package_amount = trunc(package_amount)),
    CONSTRAINT "ck_store_offer_density_positive" CHECK (density_g_per_ml IS NULL OR density_g_per_ml > 0),
    CONSTRAINT "ck_store_offer_extract_basis" CHECK (extract_percent IS NULL OR extract_basis IS NOT NULL),
    CONSTRAINT "ck_store_offer_concentration_basis" CHECK (concentration_percent IS NULL OR concentration_basis IS NOT NULL),
    CONSTRAINT "ck_store_offer_positive_quantity" CHECK (package_amount > 0)
);
CREATE TABLE "brew"."store_offer_history" (
    "id" uuid NOT NULL,
    "store_offer_id" uuid NOT NULL,
    "observed_at" timestamptz NOT NULL,
    "regular_price" numeric(18,4),
    "current_price" numeric(18,4),
    "price_whole" numeric(18,4),
    "price_milled" numeric(18,4),
    "currency" char(3) NOT NULL,
    "in_stock" boolean NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_store_offer_history" PRIMARY KEY ("id"),
    CONSTRAINT "ck_store_offer_history_value_regular_price" CHECK (regular_price <> 'NaN'::numeric AND regular_price >= 0),
    CONSTRAINT "ck_store_offer_history_value_current_price" CHECK (current_price <> 'NaN'::numeric AND current_price >= 0),
    CONSTRAINT "ck_store_offer_history_value_price_whole" CHECK (price_whole <> 'NaN'::numeric AND price_whole >= 0),
    CONSTRAINT "ck_store_offer_history_value_price_milled" CHECK (price_milled <> 'NaN'::numeric AND price_milled >= 0),
    CONSTRAINT "ck_store_offer_history_value_currency" CHECK (currency ~ '^[A-Z]{3}$')
);
CREATE TABLE "brew"."store_delivery_rule" (
    "id" uuid NOT NULL,
    "store_id" uuid NOT NULL,
    "subtotal_from" numeric(18,4) NOT NULL,
    "subtotal_to" numeric(18,4),
    "delivery_price" numeric(18,4) NOT NULL,
    "currency" char(3) NOT NULL,
    "is_active" boolean DEFAULT true NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    CONSTRAINT "pk_store_delivery_rule" PRIMARY KEY ("id"),
    CONSTRAINT "ck_store_delivery_rule_value_subtotal_from" CHECK (subtotal_from <> 'NaN'::numeric AND subtotal_from >= 0),
    CONSTRAINT "ck_store_delivery_rule_value_subtotal_to" CHECK (subtotal_to <> 'NaN'::numeric AND subtotal_to >= 0),
    CONSTRAINT "ck_store_delivery_rule_value_delivery_price" CHECK (delivery_price <> 'NaN'::numeric AND delivery_price >= 0),
    CONSTRAINT "ck_store_delivery_rule_value_currency" CHECK (currency ~ '^[A-Z]{3}$'),
    CONSTRAINT "ck_store_delivery_rule_value_concurrency_version" CHECK (concurrency_version >= 1),
    CONSTRAINT "ck_store_delivery_rule_range" CHECK (subtotal_to IS NULL OR subtotal_to > subtotal_from)
);
CREATE TABLE "brew"."shopping_list" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "brew_plan_id" uuid,
    "status" varchar(40) NOT NULL,
    "completed_at" timestamptz,
    "notes" text,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    "archived_at" timestamptz,
    CONSTRAINT "pk_shopping_list" PRIMARY KEY ("id"),
    CONSTRAINT "uq_shopping_list_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "ck_shopping_list_value_status" CHECK (status IN ('Draft', 'Open', 'Completed', 'Cancelled')),
    CONSTRAINT "ck_shopping_list_value_notes" CHECK (btrim(notes) <> ''),
    CONSTRAINT "ck_shopping_list_value_concurrency_version" CHECK (concurrency_version >= 1)
);
CREATE TABLE "brew"."shopping_list_item" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "shopping_list_id" uuid NOT NULL,
    "canonical_ingredient_id" uuid,
    "original_name" text NOT NULL,
    "required_amount" numeric(18,6) NOT NULL,
    "required_unit" varchar(40) NOT NULL,
    "store_offer_id" uuid,
    "planned_package_count" integer,
    "grain_state" varchar(40),
    "status" varchar(40) NOT NULL,
    "selected_package_amount" numeric(18,6),
    "selected_package_unit" varchar(40),
    "selected_package_price" numeric(18,4),
    "selected_currency" char(3),
    "purchased_at" timestamptz,
    "notes" text,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    CONSTRAINT "pk_shopping_list_item" PRIMARY KEY ("id"),
    CONSTRAINT "uq_shopping_list_item_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "ck_shopping_list_item_value_original_name" CHECK (btrim(original_name) <> ''),
    CONSTRAINT "ck_shopping_list_item_value_required_amount" CHECK (required_amount <> 'NaN'::numeric AND required_amount >= 0),
    CONSTRAINT "ck_shopping_list_item_value_required_unit" CHECK (required_unit IN ('g', 'ml', 'each')),
    CONSTRAINT "ck_shopping_list_item_value_planned_package_count" CHECK (planned_package_count >= 1),
    CONSTRAINT "ck_shopping_list_item_value_grain_state" CHECK (grain_state IN ('Whole', 'Milled')),
    CONSTRAINT "ck_shopping_list_item_value_status" CHECK (status IN ('Planned', 'Purchased', 'Unavailable', 'Skipped')),
    CONSTRAINT "ck_shopping_list_item_value_selected_package_amount" CHECK (selected_package_amount <> 'NaN'::numeric AND selected_package_amount >= 0),
    CONSTRAINT "ck_shopping_list_item_value_selected_package_unit" CHECK (selected_package_unit IN ('g', 'ml', 'each')),
    CONSTRAINT "ck_shopping_list_item_value_selected_package_price" CHECK (selected_package_price <> 'NaN'::numeric AND selected_package_price >= 0),
    CONSTRAINT "ck_shopping_list_item_value_selected_currency" CHECK (selected_currency ~ '^[A-Z]{3}$'),
    CONSTRAINT "ck_shopping_list_item_value_notes" CHECK (btrim(notes) <> ''),
    CONSTRAINT "ck_shopping_list_item_value_concurrency_version" CHECK (concurrency_version >= 1),
    CONSTRAINT "ck_shopping_list_item_required_count" CHECK (required_unit <> 'each' OR required_amount = trunc(required_amount)),
    CONSTRAINT "ck_shopping_list_item_positive_quantity" CHECK (required_amount > 0)
);
CREATE TABLE "brew"."knowledge_document" (
    "id" uuid NOT NULL,
    "key" text NOT NULL,
    "title" text NOT NULL,
    "kind" varchar(40) NOT NULL,
    "current_version_id" uuid,
    "is_active" boolean DEFAULT true NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    CONSTRAINT "pk_knowledge_document" PRIMARY KEY ("id"),
    CONSTRAINT "uq_knowledge_document_key" UNIQUE ("key"),
    CONSTRAINT "ck_knowledge_document_value_key" CHECK (btrim(key) <> ''),
    CONSTRAINT "ck_knowledge_document_value_title" CHECK (btrim(title) <> ''),
    CONSTRAINT "ck_knowledge_document_value_kind" CHECK (kind IN ('MarkdownGuide', 'Book', 'Article', 'Manufacturer', 'Other')),
    CONSTRAINT "ck_knowledge_document_value_concurrency_version" CHECK (concurrency_version >= 1)
);
CREATE TABLE "brew"."knowledge_document_version" (
    "id" uuid NOT NULL,
    "document_id" uuid NOT NULL,
    "edition" text NOT NULL,
    "content_hash" char(64) NOT NULL,
    "title" text NOT NULL,
    "author" text,
    "url" text,
    "source_locator" text,
    "git_revision" text,
    "content_text" text,
    "verified_at" timestamptz,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_knowledge_document_version" PRIMARY KEY ("id"),
    CONSTRAINT "uq_knowledge_document_version_content" UNIQUE ("document_id", "content_hash"),
    CONSTRAINT "uq_knowledge_document_version_anchor_document_id_id" UNIQUE ("document_id", "id"),
    CONSTRAINT "ck_knowledge_document_version_value_edition" CHECK (btrim(edition) <> ''),
    CONSTRAINT "ck_knowledge_document_version_value_content_hash" CHECK (content_hash ~ '^[0-9a-f]{64}$'),
    CONSTRAINT "ck_knowledge_document_version_value_title" CHECK (btrim(title) <> ''),
    CONSTRAINT "ck_knowledge_document_version_value_author" CHECK (btrim(author) <> ''),
    CONSTRAINT "ck_knowledge_document_version_value_url" CHECK (btrim(url) <> ''),
    CONSTRAINT "ck_knowledge_document_version_value_source_locator" CHECK (btrim(source_locator) <> ''),
    CONSTRAINT "ck_knowledge_document_version_value_git_revision" CHECK (btrim(git_revision) <> ''),
    CONSTRAINT "ck_knowledge_document_version_value_content_text" CHECK (btrim(content_text) <> ''),
    CONSTRAINT "ck_knowledge_document_version_content_location" CHECK (content_text IS NOT NULL OR source_locator IS NOT NULL OR url IS NOT NULL)
);
CREATE TABLE "brew"."knowledge_chunk" (
    "id" uuid NOT NULL,
    "document_version_id" uuid NOT NULL,
    "position" integer NOT NULL,
    "text" text NOT NULL,
    "locator" text,
    "content_hash" char(64) NOT NULL,
    "search_text" tsvector GENERATED ALWAYS AS (to_tsvector('simple'::regconfig, text)) STORED NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_knowledge_chunk" PRIMARY KEY ("id"),
    CONSTRAINT "uq_knowledge_chunk_position" UNIQUE ("document_version_id", "position"),
    CONSTRAINT "uq_knowledge_chunk_anchor_document_version_id_id" UNIQUE ("document_version_id", "id"),
    CONSTRAINT "ck_knowledge_chunk_value_position" CHECK (position >= 0),
    CONSTRAINT "ck_knowledge_chunk_value_text" CHECK (btrim(text) <> ''),
    CONSTRAINT "ck_knowledge_chunk_value_locator" CHECK (btrim(locator) <> ''),
    CONSTRAINT "ck_knowledge_chunk_value_content_hash" CHECK (content_hash ~ '^[0-9a-f]{64}$')
);
CREATE TABLE "brew"."answer_source" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "message_id" uuid NOT NULL,
    "position" integer NOT NULL,
    "kind" varchar(40) NOT NULL,
    "document_version_id" uuid,
    "chunk_id" uuid,
    "locator" text,
    "claim_label" text,
    "retrieval_score" numeric(18,6),
    "expires_at" timestamptz NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_answer_source" PRIMARY KEY ("id"),
    CONSTRAINT "uq_answer_source_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_answer_source_position" UNIQUE ("user_id", "message_id", "position"),
    CONSTRAINT "ck_answer_source_value_position" CHECK (position >= 0),
    CONSTRAINT "ck_answer_source_value_kind" CHECK (kind IN ('Markdown', 'Rag', 'ModelGeneral')),
    CONSTRAINT "ck_answer_source_value_locator" CHECK (btrim(locator) <> ''),
    CONSTRAINT "ck_answer_source_value_claim_label" CHECK (btrim(claim_label) <> ''),
    CONSTRAINT "ck_answer_source_value_retrieval_score" CHECK (retrieval_score <> 'NaN'::numeric),
    CONSTRAINT "ck_answer_source_source" CHECK ((kind = 'ModelGeneral' AND document_version_id IS NULL AND chunk_id IS NULL) OR (kind = 'Markdown' AND document_version_id IS NOT NULL AND chunk_id IS NULL) OR (kind = 'Rag' AND document_version_id IS NOT NULL AND chunk_id IS NOT NULL))
);
CREATE TABLE "brew"."recipe_share" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "recipe_id" uuid NOT NULL,
    "token_digest" bytea NOT NULL,
    "expires_at" timestamptz NOT NULL,
    "revoked_at" timestamptz,
    "recipe_version_id" uuid NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    CONSTRAINT "pk_recipe_share" PRIMARY KEY ("id"),
    CONSTRAINT "uq_recipe_share_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_recipe_share_token" UNIQUE ("token_digest"),
    CONSTRAINT "ck_recipe_share_value_token_digest" CHECK (octet_length(token_digest) = 32),
    CONSTRAINT "ck_recipe_share_value_concurrency_version" CHECK (concurrency_version >= 1),
    CONSTRAINT "ck_recipe_share_expiry" CHECK (expires_at > created_at)
);
CREATE TABLE "brew"."brew_session_share" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "brew_session_id" uuid NOT NULL,
    "token_digest" bytea NOT NULL,
    "expires_at" timestamptz NOT NULL,
    "revoked_at" timestamptz,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    CONSTRAINT "pk_brew_session_share" PRIMARY KEY ("id"),
    CONSTRAINT "uq_brew_session_share_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_brew_session_share_token" UNIQUE ("token_digest"),
    CONSTRAINT "ck_brew_session_share_value_token_digest" CHECK (octet_length(token_digest) = 32),
    CONSTRAINT "ck_brew_session_share_value_concurrency_version" CHECK (concurrency_version >= 1),
    CONSTRAINT "ck_brew_session_share_expiry" CHECK (expires_at > created_at)
);
CREATE TABLE "brew"."asset" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "storage_key" text NOT NULL,
    "kind" varchar(40) NOT NULL,
    "mime_type" text NOT NULL,
    "size_bytes" bigint NOT NULL,
    "content_hash" char(64) NOT NULL,
    "recipe_id" uuid,
    "brew_session_id" uuid,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "updated_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    "concurrency_version" bigint DEFAULT 1 NOT NULL,
    "archived_at" timestamptz,
    CONSTRAINT "pk_asset" PRIMARY KEY ("id"),
    CONSTRAINT "uq_asset_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_asset_storage" UNIQUE ("storage_key"),
    CONSTRAINT "ck_asset_value_storage_key" CHECK (btrim(storage_key) <> ''),
    CONSTRAINT "ck_asset_value_kind" CHECK (kind IN ('Label', 'Qr', 'BrewImage', 'Other')),
    CONSTRAINT "ck_asset_value_mime_type" CHECK (btrim(mime_type) <> ''),
    CONSTRAINT "ck_asset_value_size_bytes" CHECK (size_bytes >= 0),
    CONSTRAINT "ck_asset_value_content_hash" CHECK (content_hash ~ '^[0-9a-f]{64}$'),
    CONSTRAINT "ck_asset_value_concurrency_version" CHECK (concurrency_version >= 1)
);
CREATE TABLE "brew"."brew_plan_revision" (
    "id" uuid NOT NULL,
    "user_id" uuid NOT NULL,
    "brew_plan_id" uuid NOT NULL,
    "source_recipe_version_id" uuid NOT NULL,
    "revision_number" integer NOT NULL,
    "name_snapshot" text NOT NULL,
    "target_volume_ml" numeric(18,6),
    "target_volume_basis" varchar(40),
    "target_og_brix" numeric(18,6),
    "target_fg_brix" numeric(18,6),
    "target_abv_percent" numeric(18,6),
    "target_ibu" numeric(18,6),
    "target_color_ebc" numeric(18,6),
    "efficiency_percent" numeric(18,6),
    "efficiency_basis" varchar(40),
    "beer_style_id" uuid,
    "calculation_policy_id" uuid,
    "operation_id" uuid NOT NULL,
    "created_at" timestamptz DEFAULT CURRENT_TIMESTAMP NOT NULL,
    CONSTRAINT "pk_brew_plan_revision" PRIMARY KEY ("id"),
    CONSTRAINT "uq_brew_plan_revision_owner" UNIQUE ("user_id", "id"),
    CONSTRAINT "uq_brew_plan_revision_revision" UNIQUE ("user_id", "brew_plan_id", "revision_number"),
    CONSTRAINT "uq_brew_plan_revision_anchor_user_id_brew_plan_id_id" UNIQUE ("user_id", "brew_plan_id", "id"),
    CONSTRAINT "uq_brew_plan_revision_anchor_user_id_brew_plan_id__415d7aa6d95e" UNIQUE ("user_id", "brew_plan_id", "id", "source_recipe_version_id"),
    CONSTRAINT "ck_brew_plan_revision_value_revision_number" CHECK (revision_number >= 1),
    CONSTRAINT "ck_brew_plan_revision_value_name_snapshot" CHECK (btrim(name_snapshot) <> ''),
    CONSTRAINT "ck_brew_plan_revision_value_target_volume_ml" CHECK (target_volume_ml <> 'NaN'::numeric AND target_volume_ml >= 0),
    CONSTRAINT "ck_brew_plan_revision_value_target_volume_basis" CHECK (target_volume_basis IN ('PreBoil', 'PostBoil', 'IntoFermenter', 'Packaged')),
    CONSTRAINT "ck_brew_plan_revision_value_target_og_brix" CHECK (target_og_brix <> 'NaN'::numeric AND target_og_brix >= 0 AND target_og_brix <= 100),
    CONSTRAINT "ck_brew_plan_revision_value_target_fg_brix" CHECK (target_fg_brix <> 'NaN'::numeric AND target_fg_brix <= 100),
    CONSTRAINT "ck_brew_plan_revision_value_target_abv_percent" CHECK (target_abv_percent <> 'NaN'::numeric AND target_abv_percent >= 0 AND target_abv_percent <= 100),
    CONSTRAINT "ck_brew_plan_revision_value_target_ibu" CHECK (target_ibu <> 'NaN'::numeric AND target_ibu >= 0),
    CONSTRAINT "ck_brew_plan_revision_value_target_color_ebc" CHECK (target_color_ebc <> 'NaN'::numeric AND target_color_ebc >= 0),
    CONSTRAINT "ck_brew_plan_revision_value_efficiency_percent" CHECK (efficiency_percent <> 'NaN'::numeric AND efficiency_percent >= 0 AND efficiency_percent <= 100),
    CONSTRAINT "ck_brew_plan_revision_value_efficiency_basis" CHECK (efficiency_basis IN ('MashExtraction', 'IntoFermenter')),
    CONSTRAINT "ck_brew_plan_revision_volume_basis" CHECK ((target_volume_ml IS NULL) = (target_volume_basis IS NULL)),
    CONSTRAINT "ck_brew_plan_revision_efficiency_basis" CHECK ((efficiency_percent IS NULL) = (efficiency_basis IS NULL))
);
ALTER TABLE "brew"."user_identity" ADD CONSTRAINT "fk_user_identity_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."telegram_access" ADD CONSTRAINT "fk_telegram_access_changed_by_user_id" FOREIGN KEY ("changed_by_user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."api_session" ADD CONSTRAINT "fk_api_session_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."user_settings" ADD CONSTRAINT "fk_user_settings_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."user_settings" ADD CONSTRAINT "fk_user_settings_user_id_default_density_device_id" FOREIGN KEY ("user_id", "default_density_device_id") REFERENCES "brew"."measurement_device" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."domain_operation" ADD CONSTRAINT "fk_domain_operation_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."domain_operation" ADD CONSTRAINT "fk_domain_operation_user_id_source_message_id" FOREIGN KEY ("user_id", "source_message_id") REFERENCES "brew"."conversation_message" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."domain_operation" ADD CONSTRAINT "fk_domain_operation_user_id_confirmation_source_message_id" FOREIGN KEY ("user_id", "confirmation_source_message_id") REFERENCES "brew"."conversation_message" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."domain_operation" ADD CONSTRAINT "fk_domain_operation_user_id_target_plan_id" FOREIGN KEY ("user_id", "target_plan_id") REFERENCES "brew"."brew_plan" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."domain_operation" ADD CONSTRAINT "fk_domain_operation_user_id_target_session_id" FOREIGN KEY ("user_id", "target_session_id") REFERENCES "brew"."brew_session" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."domain_operation" ADD CONSTRAINT "fk_domain_operation_user_id_candidate_recipe_version_id" FOREIGN KEY ("user_id", "candidate_recipe_version_id") REFERENCES "brew"."recipe_version" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."domain_operation" ADD CONSTRAINT "fk_domain_operation_user_id_candidate_measurement_revision_id" FOREIGN KEY ("user_id", "candidate_measurement_revision_id") REFERENCES "brew"."measurement_revision" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."domain_operation" ADD CONSTRAINT "fk_domain_operation_user_id_candidate_usage_revision_id" FOREIGN KEY ("user_id", "candidate_usage_revision_id") REFERENCES "brew"."brew_usage_revision" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."operation_expectation" ADD CONSTRAINT "fk_operation_expectation_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."operation_expectation" ADD CONSTRAINT "fk_operation_expectation_user_id_operation_id" FOREIGN KEY ("user_id", "operation_id") REFERENCES "brew"."domain_operation" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."operation_stock_line" ADD CONSTRAINT "fk_operation_stock_line_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."operation_stock_line" ADD CONSTRAINT "fk_operation_stock_line_user_id_operation_id" FOREIGN KEY ("user_id", "operation_id") REFERENCES "brew"."domain_operation" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."operation_stock_line" ADD CONSTRAINT "fk_operation_stock_line_user_id_inventory_item_id" FOREIGN KEY ("user_id", "inventory_item_id") REFERENCES "brew"."inventory_item" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."operation_stock_line" ADD CONSTRAINT "fk_operation_stock_line_user_id_inventory_item_id__a09514e30104" FOREIGN KEY ("user_id", "inventory_item_id", "existing_usage_id") REFERENCES "brew"."brew_ingredient_usage" ("user_id", "inventory_item_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."operation_stock_line" ADD CONSTRAINT "fk_operation_stock_line_user_id_inventory_item_id__7e01b4613dd7" FOREIGN KEY ("user_id", "inventory_item_id", "existing_transaction_id") REFERENCES "brew"."inventory_transaction" ("user_id", "inventory_item_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."operation_plan_impact" ADD CONSTRAINT "fk_operation_plan_impact_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."operation_plan_impact" ADD CONSTRAINT "fk_operation_plan_impact_user_id_operation_id" FOREIGN KEY ("user_id", "operation_id") REFERENCES "brew"."domain_operation" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."operation_plan_impact" ADD CONSTRAINT "fk_operation_plan_impact_user_id_reservation_id" FOREIGN KEY ("user_id", "reservation_id") REFERENCES "brew"."inventory_reservation" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."domain_audit" ADD CONSTRAINT "fk_domain_audit_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."domain_audit" ADD CONSTRAINT "fk_domain_audit_user_id_operation_id" FOREIGN KEY ("user_id", "operation_id") REFERENCES "brew"."domain_operation" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."canonical_ingredient" ADD CONSTRAINT "fk_canonical_ingredient_parent_id" FOREIGN KEY ("parent_id") REFERENCES "brew"."canonical_ingredient" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."canonical_ingredient_tag" ADD CONSTRAINT "fk_canonical_ingredient_tag_canonical_ingredient_id" FOREIGN KEY ("canonical_ingredient_id") REFERENCES "brew"."canonical_ingredient" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."canonical_ingredient_tag" ADD CONSTRAINT "fk_canonical_ingredient_tag_tag_id" FOREIGN KEY ("tag_id") REFERENCES "brew"."ingredient_tag" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."beer_style" ADD CONSTRAINT "fk_beer_style_source_document_version_id" FOREIGN KEY ("source_document_version_id") REFERENCES "brew"."knowledge_document_version" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."ingredient_reference" ADD CONSTRAINT "fk_ingredient_reference_canonical_ingredient_id" FOREIGN KEY ("canonical_ingredient_id") REFERENCES "brew"."canonical_ingredient" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."ingredient_reference" ADD CONSTRAINT "fk_ingredient_reference_source_document_version_id" FOREIGN KEY ("source_document_version_id") REFERENCES "brew"."knowledge_document_version" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."calculation_policy" ADD CONSTRAINT "fk_calculation_policy_source_document_version_id" FOREIGN KEY ("source_document_version_id") REFERENCES "brew"."knowledge_document_version" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."equipment" ADD CONSTRAINT "fk_equipment_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."equipment_power" ADD CONSTRAINT "fk_equipment_power_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."equipment_power" ADD CONSTRAINT "fk_equipment_power_user_id_equipment_id" FOREIGN KEY ("user_id", "equipment_id") REFERENCES "brew"."equipment" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."equipment_performance" ADD CONSTRAINT "fk_equipment_performance_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."equipment_performance" ADD CONSTRAINT "fk_equipment_performance_user_id_equipment_id" FOREIGN KEY ("user_id", "equipment_id") REFERENCES "brew"."equipment" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."equipment_performance" ADD CONSTRAINT "fk_equipment_performance_user_id_decision_operation_id" FOREIGN KEY ("user_id", "decision_operation_id") REFERENCES "brew"."domain_operation" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."equipment_performance" ADD CONSTRAINT "fk_equipment_performance_user_id_equipment_id_power_id" FOREIGN KEY ("user_id", "equipment_id", "power_id") REFERENCES "brew"."equipment_power" ("user_id", "equipment_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."measurement_device" ADD CONSTRAINT "fk_measurement_device_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."measurement_device" ADD CONSTRAINT "fk_measurement_device_user_id_equipment_id" FOREIGN KEY ("user_id", "equipment_id") REFERENCES "brew"."equipment" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."water_profile" ADD CONSTRAINT "fk_water_profile_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."water_profile" ADD CONSTRAINT "fk_water_profile_source_document_version_id" FOREIGN KEY ("source_document_version_id") REFERENCES "brew"."knowledge_document_version" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."recipe" ADD CONSTRAINT "fk_recipe_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."recipe" ADD CONSTRAINT "fk_recipe_copied_from_recipe_id" FOREIGN KEY ("copied_from_recipe_id") REFERENCES "brew"."recipe" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."recipe" ADD CONSTRAINT "fk_recipe_user_id_id_current_version_id" FOREIGN KEY ("user_id", "id", "current_version_id") REFERENCES "brew"."recipe_version" ("user_id", "recipe_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."recipe_version" ADD CONSTRAINT "fk_recipe_version_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."recipe_version" ADD CONSTRAINT "fk_recipe_version_user_id_recipe_id" FOREIGN KEY ("user_id", "recipe_id") REFERENCES "brew"."recipe" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."recipe_version" ADD CONSTRAINT "fk_recipe_version_beer_style_id" FOREIGN KEY ("beer_style_id") REFERENCES "brew"."beer_style" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."recipe_version" ADD CONSTRAINT "fk_recipe_version_calculation_policy_id" FOREIGN KEY ("calculation_policy_id") REFERENCES "brew"."calculation_policy" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."recipe_version" ADD CONSTRAINT "fk_recipe_version_user_id_proposal_operation_id" FOREIGN KEY ("user_id", "proposal_operation_id") REFERENCES "brew"."domain_operation" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."recipe_version" ADD CONSTRAINT "fk_recipe_version_user_id_recipe_id_parent_version_id" FOREIGN KEY ("user_id", "recipe_id", "parent_version_id") REFERENCES "brew"."recipe_version" ("user_id", "recipe_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."recipe_ingredient" ADD CONSTRAINT "fk_recipe_ingredient_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."recipe_ingredient" ADD CONSTRAINT "fk_recipe_ingredient_user_id_recipe_version_id" FOREIGN KEY ("user_id", "recipe_version_id") REFERENCES "brew"."recipe_version" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."recipe_ingredient" ADD CONSTRAINT "fk_recipe_ingredient_canonical_ingredient_id" FOREIGN KEY ("canonical_ingredient_id") REFERENCES "brew"."canonical_ingredient" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."recipe_step" ADD CONSTRAINT "fk_recipe_step_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."recipe_step" ADD CONSTRAINT "fk_recipe_step_user_id_recipe_version_id" FOREIGN KEY ("user_id", "recipe_version_id") REFERENCES "brew"."recipe_version" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."recipe_step" ADD CONSTRAINT "fk_recipe_step_user_id_recipe_version_id_parent_step_id" FOREIGN KEY ("user_id", "recipe_version_id", "parent_step_id") REFERENCES "brew"."recipe_step" ("user_id", "recipe_version_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."recipe_step" ADD CONSTRAINT "fk_recipe_step_user_id_recipe_version_id_ingredient_id" FOREIGN KEY ("user_id", "recipe_version_id", "ingredient_id") REFERENCES "brew"."recipe_ingredient" ("user_id", "recipe_version_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan" ADD CONSTRAINT "fk_brew_plan_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan" ADD CONSTRAINT "fk_brew_plan_user_id_source_recipe_version_id" FOREIGN KEY ("user_id", "source_recipe_version_id") REFERENCES "brew"."recipe_version" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan" ADD CONSTRAINT "fk_brew_plan_user_id_id_current_revision_id" FOREIGN KEY ("user_id", "id", "current_revision_id") REFERENCES "brew"."brew_plan_revision" ("user_id", "brew_plan_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE "brew"."brew_plan" ADD CONSTRAINT "fk_brew_plan_user_id_id_frozen_revision_id" FOREIGN KEY ("user_id", "id", "frozen_revision_id") REFERENCES "brew"."brew_plan_revision" ("user_id", "brew_plan_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan" ADD CONSTRAINT "fk_brew_plan_user_id_id_current_revision_id_curren_260c84b9b1d7" FOREIGN KEY ("user_id", "id", "current_revision_id", "current_calculation_id") REFERENCES "brew"."brew_calculation" ("user_id", "brew_plan_id", "plan_revision_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_ingredient" ADD CONSTRAINT "fk_brew_plan_ingredient_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_ingredient" ADD CONSTRAINT "fk_brew_plan_ingredient_canonical_ingredient_id" FOREIGN KEY ("canonical_ingredient_id") REFERENCES "brew"."canonical_ingredient" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_ingredient" ADD CONSTRAINT "fk_brew_plan_ingredient_user_id_unmapped_package_id" FOREIGN KEY ("user_id", "unmapped_package_id") REFERENCES "brew"."inventory_item" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_ingredient" ADD CONSTRAINT "fk_brew_plan_ingredient_ingredient_reference_id" FOREIGN KEY ("ingredient_reference_id") REFERENCES "brew"."ingredient_reference" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_ingredient" ADD CONSTRAINT "fk_brew_plan_ingredient_user_id_brew_plan_id_plan__376f8636a9a1" FOREIGN KEY ("user_id", "brew_plan_id", "plan_revision_id", "source_recipe_version_id") REFERENCES "brew"."brew_plan_revision" ("user_id", "brew_plan_id", "id", "source_recipe_version_id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_ingredient" ADD CONSTRAINT "fk_brew_plan_ingredient_user_id_source_recipe_vers_4cd3a171460f" FOREIGN KEY ("user_id", "source_recipe_version_id", "source_ingredient_id") REFERENCES "brew"."recipe_ingredient" ("user_id", "recipe_version_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_step" ADD CONSTRAINT "fk_brew_plan_step_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_step" ADD CONSTRAINT "fk_brew_plan_step_user_id_brew_plan_id_plan_revisi_625dcf84d1f1" FOREIGN KEY ("user_id", "brew_plan_id", "plan_revision_id", "source_recipe_version_id") REFERENCES "brew"."brew_plan_revision" ("user_id", "brew_plan_id", "id", "source_recipe_version_id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_step" ADD CONSTRAINT "fk_brew_plan_step_user_id_source_recipe_version_id_98cdc871d28d" FOREIGN KEY ("user_id", "source_recipe_version_id", "source_step_id") REFERENCES "brew"."recipe_step" ("user_id", "recipe_version_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_step" ADD CONSTRAINT "fk_brew_plan_step_user_id_brew_plan_id_plan_revisi_3846fe191a3f" FOREIGN KEY ("user_id", "brew_plan_id", "plan_revision_id", "parent_step_id") REFERENCES "brew"."brew_plan_step" ("user_id", "brew_plan_id", "plan_revision_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_step" ADD CONSTRAINT "fk_brew_plan_step_user_id_brew_plan_id_plan_revisi_3f6506d147b0" FOREIGN KEY ("user_id", "brew_plan_id", "plan_revision_id", "ingredient_id") REFERENCES "brew"."brew_plan_ingredient" ("user_id", "brew_plan_id", "plan_revision_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_equipment" ADD CONSTRAINT "fk_brew_plan_equipment_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_equipment" ADD CONSTRAINT "fk_brew_plan_equipment_user_id_brew_plan_id" FOREIGN KEY ("user_id", "brew_plan_id") REFERENCES "brew"."brew_plan" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_equipment" ADD CONSTRAINT "fk_brew_plan_equipment_user_id_equipment_id" FOREIGN KEY ("user_id", "equipment_id") REFERENCES "brew"."equipment" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_equipment" ADD CONSTRAINT "fk_brew_plan_equipment_user_id_brew_plan_id_plan_revision_id" FOREIGN KEY ("user_id", "brew_plan_id", "plan_revision_id") REFERENCES "brew"."brew_plan_revision" ("user_id", "brew_plan_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_equipment" ADD CONSTRAINT "fk_brew_plan_equipment_user_id_equipment_id_power_id" FOREIGN KEY ("user_id", "equipment_id", "power_id") REFERENCES "brew"."equipment_power" ("user_id", "equipment_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_water" ADD CONSTRAINT "fk_brew_plan_water_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_water" ADD CONSTRAINT "fk_brew_plan_water_user_id_brew_plan_id" FOREIGN KEY ("user_id", "brew_plan_id") REFERENCES "brew"."brew_plan" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_water" ADD CONSTRAINT "fk_brew_plan_water_user_id_water_profile_id" FOREIGN KEY ("user_id", "water_profile_id") REFERENCES "brew"."water_profile" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_water" ADD CONSTRAINT "fk_brew_plan_water_user_id_brew_plan_id_plan_revision_id" FOREIGN KEY ("user_id", "brew_plan_id", "plan_revision_id") REFERENCES "brew"."brew_plan_revision" ("user_id", "brew_plan_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_water_addition" ADD CONSTRAINT "fk_brew_plan_water_addition_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_water_addition" ADD CONSTRAINT "fk_brew_plan_water_addition_user_id_brew_plan_id_p_56f639919c91" FOREIGN KEY ("user_id", "brew_plan_id", "plan_revision_id") REFERENCES "brew"."brew_plan_revision" ("user_id", "brew_plan_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_water_addition" ADD CONSTRAINT "fk_brew_plan_water_addition_user_id_brew_plan_id_p_27900523c768" FOREIGN KEY ("user_id", "brew_plan_id", "plan_revision_id", "water_group_id") REFERENCES "brew"."brew_plan_water" ("user_id", "brew_plan_id", "plan_revision_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_water_addition" ADD CONSTRAINT "fk_brew_plan_water_addition_user_id_brew_plan_id_p_230e9729c2d6" FOREIGN KEY ("user_id", "brew_plan_id", "plan_revision_id", "ingredient_id") REFERENCES "brew"."brew_plan_ingredient" ("user_id", "brew_plan_id", "plan_revision_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."inventory_item" ADD CONSTRAINT "fk_inventory_item_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."inventory_item" ADD CONSTRAINT "fk_inventory_item_canonical_ingredient_id" FOREIGN KEY ("canonical_ingredient_id") REFERENCES "brew"."canonical_ingredient" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."inventory_item" ADD CONSTRAINT "fk_inventory_item_user_id_shopping_list_item_id" FOREIGN KEY ("user_id", "shopping_list_item_id") REFERENCES "brew"."shopping_list_item" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."inventory_item" ADD CONSTRAINT "fk_inventory_item_user_id_id_current_valuation_id" FOREIGN KEY ("user_id", "id", "current_valuation_id") REFERENCES "brew"."inventory_valuation" ("user_id", "inventory_item_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."inventory_valuation" ADD CONSTRAINT "fk_inventory_valuation_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."inventory_valuation" ADD CONSTRAINT "fk_inventory_valuation_user_id_inventory_item_id" FOREIGN KEY ("user_id", "inventory_item_id") REFERENCES "brew"."inventory_item" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."inventory_valuation" ADD CONSTRAINT "fk_inventory_valuation_user_id_operation_id" FOREIGN KEY ("user_id", "operation_id") REFERENCES "brew"."domain_operation" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."inventory_transaction" ADD CONSTRAINT "fk_inventory_transaction_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."inventory_transaction" ADD CONSTRAINT "fk_inventory_transaction_user_id_inventory_item_id" FOREIGN KEY ("user_id", "inventory_item_id") REFERENCES "brew"."inventory_item" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."inventory_transaction" ADD CONSTRAINT "fk_inventory_transaction_user_id_operation_id" FOREIGN KEY ("user_id", "operation_id") REFERENCES "brew"."domain_operation" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."inventory_transaction" ADD CONSTRAINT "fk_inventory_transaction_user_id_inventory_item_id_d11e0dfda39b" FOREIGN KEY ("user_id", "inventory_item_id", "correction_of_id") REFERENCES "brew"."inventory_transaction" ("user_id", "inventory_item_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."inventory_reservation" ADD CONSTRAINT "fk_inventory_reservation_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."inventory_reservation" ADD CONSTRAINT "fk_inventory_reservation_canonical_ingredient_id" FOREIGN KEY ("canonical_ingredient_id") REFERENCES "brew"."canonical_ingredient" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."inventory_reservation" ADD CONSTRAINT "fk_inventory_reservation_user_id_inventory_item_id" FOREIGN KEY ("user_id", "inventory_item_id") REFERENCES "brew"."inventory_item" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."inventory_reservation" ADD CONSTRAINT "fk_inventory_reservation_user_id_brew_plan_id_plan_revision_id" FOREIGN KEY ("user_id", "brew_plan_id", "plan_revision_id") REFERENCES "brew"."brew_plan_revision" ("user_id", "brew_plan_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."inventory_reservation" ADD CONSTRAINT "fk_inventory_reservation_user_id_brew_plan_id_plan_e84eb1875763" FOREIGN KEY ("user_id", "brew_plan_id", "plan_revision_id", "plan_ingredient_id") REFERENCES "brew"."brew_plan_ingredient" ("user_id", "brew_plan_id", "plan_revision_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."reservation_event" ADD CONSTRAINT "fk_reservation_event_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."reservation_event" ADD CONSTRAINT "fk_reservation_event_user_id_reservation_id" FOREIGN KEY ("user_id", "reservation_id") REFERENCES "brew"."inventory_reservation" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."reservation_event" ADD CONSTRAINT "fk_reservation_event_user_id_operation_id" FOREIGN KEY ("user_id", "operation_id") REFERENCES "brew"."domain_operation" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."inventory_mapping_event" ADD CONSTRAINT "fk_inventory_mapping_event_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."inventory_mapping_event" ADD CONSTRAINT "fk_inventory_mapping_event_user_id_inventory_item_id" FOREIGN KEY ("user_id", "inventory_item_id") REFERENCES "brew"."inventory_item" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."inventory_mapping_event" ADD CONSTRAINT "fk_inventory_mapping_event_old_canonical_id" FOREIGN KEY ("old_canonical_id") REFERENCES "brew"."canonical_ingredient" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."inventory_mapping_event" ADD CONSTRAINT "fk_inventory_mapping_event_new_canonical_id" FOREIGN KEY ("new_canonical_id") REFERENCES "brew"."canonical_ingredient" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."inventory_mapping_event" ADD CONSTRAINT "fk_inventory_mapping_event_user_id_operation_id" FOREIGN KEY ("user_id", "operation_id") REFERENCES "brew"."domain_operation" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."ingredient_stock_policy" ADD CONSTRAINT "fk_ingredient_stock_policy_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."ingredient_stock_policy" ADD CONSTRAINT "fk_ingredient_stock_policy_canonical_ingredient_id" FOREIGN KEY ("canonical_ingredient_id") REFERENCES "brew"."canonical_ingredient" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_session" ADD CONSTRAINT "fk_brew_session_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_session" ADD CONSTRAINT "fk_brew_session_user_id_brew_plan_id" FOREIGN KEY ("user_id", "brew_plan_id") REFERENCES "brew"."brew_plan" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_session" ADD CONSTRAINT "fk_brew_session_user_id_brew_plan_id_plan_revision_id" FOREIGN KEY ("user_id", "brew_plan_id", "plan_revision_id") REFERENCES "brew"."brew_plan" ("user_id", "id", "frozen_revision_id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_session" ADD CONSTRAINT "fk_brew_session_user_id_id_current_calculation_id" FOREIGN KEY ("user_id", "id", "current_calculation_id") REFERENCES "brew"."brew_calculation" ("user_id", "brew_session_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_session_step" ADD CONSTRAINT "fk_brew_session_step_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_session_step" ADD CONSTRAINT "fk_brew_session_step_user_id_brew_plan_id_plan_rev_7e843b744d38" FOREIGN KEY ("user_id", "brew_plan_id", "plan_revision_id", "brew_session_id") REFERENCES "brew"."brew_session" ("user_id", "brew_plan_id", "plan_revision_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_session_step" ADD CONSTRAINT "fk_brew_session_step_user_id_brew_plan_id_plan_rev_16a4c02beda6" FOREIGN KEY ("user_id", "brew_plan_id", "plan_revision_id", "plan_step_id") REFERENCES "brew"."brew_plan_step" ("user_id", "brew_plan_id", "plan_revision_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_session_step" ADD CONSTRAINT "fk_brew_session_step_user_id_brew_session_id_parent_step_id" FOREIGN KEY ("user_id", "brew_session_id", "parent_step_id") REFERENCES "brew"."brew_session_step" ("user_id", "brew_session_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_ingredient_usage" ADD CONSTRAINT "fk_brew_ingredient_usage_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_ingredient_usage" ADD CONSTRAINT "fk_brew_ingredient_usage_user_id_inventory_item_id" FOREIGN KEY ("user_id", "inventory_item_id") REFERENCES "brew"."inventory_item" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_ingredient_usage" ADD CONSTRAINT "fk_brew_ingredient_usage_canonical_ingredient_id" FOREIGN KEY ("canonical_ingredient_id") REFERENCES "brew"."canonical_ingredient" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_ingredient_usage" ADD CONSTRAINT "fk_brew_ingredient_usage_user_id_brew_plan_id_plan_655ce8d24388" FOREIGN KEY ("user_id", "brew_plan_id", "plan_revision_id", "brew_session_id") REFERENCES "brew"."brew_session" ("user_id", "brew_plan_id", "plan_revision_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_ingredient_usage" ADD CONSTRAINT "fk_brew_ingredient_usage_user_id_brew_plan_id_plan_e2d6ac20b527" FOREIGN KEY ("user_id", "brew_plan_id", "plan_revision_id", "plan_ingredient_id") REFERENCES "brew"."brew_plan_ingredient" ("user_id", "brew_plan_id", "plan_revision_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_ingredient_usage" ADD CONSTRAINT "fk_brew_ingredient_usage_user_id_id_current_revision_id" FOREIGN KEY ("user_id", "id", "current_revision_id") REFERENCES "brew"."brew_usage_revision" ("user_id", "usage_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_usage_revision" ADD CONSTRAINT "fk_brew_usage_revision_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_usage_revision" ADD CONSTRAINT "fk_brew_usage_revision_user_id_operation_id" FOREIGN KEY ("user_id", "operation_id") REFERENCES "brew"."domain_operation" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_usage_revision" ADD CONSTRAINT "fk_brew_usage_revision_canonical_at_use_id" FOREIGN KEY ("canonical_at_use_id") REFERENCES "brew"."canonical_ingredient" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_usage_revision" ADD CONSTRAINT "fk_brew_usage_revision_user_id_valuation_id" FOREIGN KEY ("user_id", "valuation_id") REFERENCES "brew"."inventory_valuation" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_usage_revision" ADD CONSTRAINT "fk_brew_usage_revision_user_id_brew_session_id_usage_id" FOREIGN KEY ("user_id", "brew_session_id", "usage_id") REFERENCES "brew"."brew_ingredient_usage" ("user_id", "brew_session_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."usage_ledger_allocation" ADD CONSTRAINT "fk_usage_ledger_allocation_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."usage_ledger_allocation" ADD CONSTRAINT "fk_usage_ledger_allocation_user_id_operation_id" FOREIGN KEY ("user_id", "operation_id") REFERENCES "brew"."domain_operation" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."usage_ledger_allocation" ADD CONSTRAINT "fk_usage_ledger_allocation_user_id_inventory_item_id_usage_id" FOREIGN KEY ("user_id", "inventory_item_id", "usage_id") REFERENCES "brew"."brew_ingredient_usage" ("user_id", "inventory_item_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."usage_ledger_allocation" ADD CONSTRAINT "fk_usage_ledger_allocation_user_id_inventory_item__d7681684108f" FOREIGN KEY ("user_id", "inventory_item_id", "transaction_id") REFERENCES "brew"."inventory_transaction" ("user_id", "inventory_item_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."usage_ledger_allocation" ADD CONSTRAINT "fk_usage_ledger_allocation_user_id_inventory_item__8a225a3d3452" FOREIGN KEY ("user_id", "inventory_item_id", "reverses_id") REFERENCES "brew"."usage_ledger_allocation" ("user_id", "inventory_item_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_measurement" ADD CONSTRAINT "fk_brew_measurement_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_measurement" ADD CONSTRAINT "fk_brew_measurement_user_id_brew_session_id" FOREIGN KEY ("user_id", "brew_session_id") REFERENCES "brew"."brew_session" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_measurement" ADD CONSTRAINT "fk_brew_measurement_user_id_id_current_revision_id" FOREIGN KEY ("user_id", "id", "current_revision_id") REFERENCES "brew"."measurement_revision" ("user_id", "measurement_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."measurement_revision" ADD CONSTRAINT "fk_measurement_revision_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."measurement_revision" ADD CONSTRAINT "fk_measurement_revision_user_id_operation_id" FOREIGN KEY ("user_id", "operation_id") REFERENCES "brew"."domain_operation" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."measurement_revision" ADD CONSTRAINT "fk_measurement_revision_user_id_device_id" FOREIGN KEY ("user_id", "device_id") REFERENCES "brew"."measurement_device" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."measurement_revision" ADD CONSTRAINT "fk_measurement_revision_user_id_brew_session_id_measurement_id" FOREIGN KEY ("user_id", "brew_session_id", "measurement_id") REFERENCES "brew"."brew_measurement" ("user_id", "brew_session_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."measurement_revision" ADD CONSTRAINT "fk_measurement_revision_user_id_brew_session_id_step_id" FOREIGN KEY ("user_id", "brew_session_id", "step_id") REFERENCES "brew"."brew_session_step" ("user_id", "brew_session_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."measurement_correction" ADD CONSTRAINT "fk_measurement_correction_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."measurement_correction" ADD CONSTRAINT "fk_measurement_correction_user_id_brew_session_id__ba69d5f087ab" FOREIGN KEY ("user_id", "brew_session_id", "measurement_revision_id") REFERENCES "brew"."measurement_revision" ("user_id", "brew_session_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."measurement_correction" ADD CONSTRAINT "fk_measurement_correction_user_id_brew_session_id__4fcdf2bf3286" FOREIGN KEY ("user_id", "brew_session_id", "original_extract_revision_id") REFERENCES "brew"."measurement_revision" ("user_id", "brew_session_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_measurement_selection" ADD CONSTRAINT "fk_brew_measurement_selection_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_measurement_selection" ADD CONSTRAINT "fk_brew_measurement_selection_user_id_operation_id" FOREIGN KEY ("user_id", "operation_id") REFERENCES "brew"."domain_operation" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_measurement_selection" ADD CONSTRAINT "fk_brew_measurement_selection_user_id_brew_session_1b6c08fe1c95" FOREIGN KEY ("user_id", "brew_session_id", "measurement_id") REFERENCES "brew"."brew_measurement" ("user_id", "brew_session_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_calculation" ADD CONSTRAINT "fk_brew_calculation_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_calculation" ADD CONSTRAINT "fk_brew_calculation_user_id_brew_plan_id" FOREIGN KEY ("user_id", "brew_plan_id") REFERENCES "brew"."brew_plan" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_calculation" ADD CONSTRAINT "fk_brew_calculation_calculation_policy_id" FOREIGN KEY ("calculation_policy_id") REFERENCES "brew"."calculation_policy" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_calculation" ADD CONSTRAINT "fk_brew_calculation_user_id_brew_plan_id_plan_revision_id" FOREIGN KEY ("user_id", "brew_plan_id", "plan_revision_id") REFERENCES "brew"."brew_plan_revision" ("user_id", "brew_plan_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_calculation" ADD CONSTRAINT "fk_brew_calculation_user_id_brew_plan_id_plan_revi_be37c80eb3b6" FOREIGN KEY ("user_id", "brew_plan_id", "plan_revision_id", "brew_session_id") REFERENCES "brew"."brew_session" ("user_id", "brew_plan_id", "plan_revision_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."calculation_usage_input" ADD CONSTRAINT "fk_calculation_usage_input_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."calculation_usage_input" ADD CONSTRAINT "fk_calculation_usage_input_canonical_at_calculation_id" FOREIGN KEY ("canonical_at_calculation_id") REFERENCES "brew"."canonical_ingredient" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."calculation_usage_input" ADD CONSTRAINT "fk_calculation_usage_input_ingredient_reference_id" FOREIGN KEY ("ingredient_reference_id") REFERENCES "brew"."ingredient_reference" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."calculation_usage_input" ADD CONSTRAINT "fk_calculation_usage_input_user_id_brew_session_id_409b50a1ad75" FOREIGN KEY ("user_id", "brew_session_id", "calculation_id") REFERENCES "brew"."brew_calculation" ("user_id", "brew_session_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."calculation_usage_input" ADD CONSTRAINT "fk_calculation_usage_input_user_id_brew_session_id_739b151de47c" FOREIGN KEY ("user_id", "brew_session_id", "usage_revision_id") REFERENCES "brew"."brew_usage_revision" ("user_id", "brew_session_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."calculation_measurement_input" ADD CONSTRAINT "fk_calculation_measurement_input_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."calculation_measurement_input" ADD CONSTRAINT "fk_calculation_measurement_input_user_id_brew_sess_76228d82ca43" FOREIGN KEY ("user_id", "brew_session_id", "calculation_id") REFERENCES "brew"."brew_calculation" ("user_id", "brew_session_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."calculation_measurement_input" ADD CONSTRAINT "fk_calculation_measurement_input_user_id_brew_sess_10d27cc78c7d" FOREIGN KEY ("user_id", "brew_session_id", "measurement_revision_id") REFERENCES "brew"."measurement_revision" ("user_id", "brew_session_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."calculation_measurement_input" ADD CONSTRAINT "fk_calculation_measurement_input_user_id_measureme_9b917840b1c3" FOREIGN KEY ("user_id", "measurement_revision_id", "correction_id") REFERENCES "brew"."measurement_correction" ("user_id", "measurement_revision_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_event" ADD CONSTRAINT "fk_brew_event_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_event" ADD CONSTRAINT "fk_brew_event_user_id_brew_session_id" FOREIGN KEY ("user_id", "brew_session_id") REFERENCES "brew"."brew_session" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_event" ADD CONSTRAINT "fk_brew_event_user_id_operation_id" FOREIGN KEY ("user_id", "operation_id") REFERENCES "brew"."domain_operation" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_event" ADD CONSTRAINT "fk_brew_event_user_id_brew_session_id_step_id" FOREIGN KEY ("user_id", "brew_session_id", "step_id") REFERENCES "brew"."brew_session_step" ("user_id", "brew_session_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_event" ADD CONSTRAINT "fk_brew_event_user_id_brew_session_id_usage_id" FOREIGN KEY ("user_id", "brew_session_id", "usage_id") REFERENCES "brew"."brew_ingredient_usage" ("user_id", "brew_session_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_event" ADD CONSTRAINT "fk_brew_event_user_id_brew_session_id_measurement_id" FOREIGN KEY ("user_id", "brew_session_id", "measurement_id") REFERENCES "brew"."brew_measurement" ("user_id", "brew_session_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_equipment_use" ADD CONSTRAINT "fk_brew_equipment_use_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_equipment_use" ADD CONSTRAINT "fk_brew_equipment_use_user_id_equipment_id" FOREIGN KEY ("user_id", "equipment_id") REFERENCES "brew"."equipment" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_equipment_use" ADD CONSTRAINT "fk_brew_equipment_use_user_id_brew_plan_id_plan_re_95c30e23ed4c" FOREIGN KEY ("user_id", "brew_plan_id", "plan_revision_id", "brew_session_id") REFERENCES "brew"."brew_session" ("user_id", "brew_plan_id", "plan_revision_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_equipment_use" ADD CONSTRAINT "fk_brew_equipment_use_user_id_brew_plan_id_plan_re_b2d4f5e07855" FOREIGN KEY ("user_id", "brew_plan_id", "plan_revision_id", "plan_equipment_id") REFERENCES "brew"."brew_plan_equipment" ("user_id", "brew_plan_id", "plan_revision_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_equipment_use" ADD CONSTRAINT "fk_brew_equipment_use_user_id_brew_session_id_end_event_id" FOREIGN KEY ("user_id", "brew_session_id", "end_event_id") REFERENCES "brew"."brew_event" ("user_id", "brew_session_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."packaging_entry" ADD CONSTRAINT "fk_packaging_entry_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."packaging_entry" ADD CONSTRAINT "fk_packaging_entry_user_id_brew_session_id" FOREIGN KEY ("user_id", "brew_session_id") REFERENCES "brew"."brew_session" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."packaging_entry" ADD CONSTRAINT "fk_packaging_entry_user_id_operation_id" FOREIGN KEY ("user_id", "operation_id") REFERENCES "brew"."domain_operation" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."telegram_inbox" ADD CONSTRAINT "fk_telegram_inbox_verified_user_id" FOREIGN KEY ("verified_user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."conversation" ADD CONSTRAINT "fk_conversation_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."conversation" ADD CONSTRAINT "fk_conversation_user_id_identity_id" FOREIGN KEY ("user_id", "identity_id") REFERENCES "brew"."user_identity" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."conversation" ADD CONSTRAINT "fk_conversation_user_id_active_plan_id" FOREIGN KEY ("user_id", "active_plan_id") REFERENCES "brew"."brew_plan" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."conversation" ADD CONSTRAINT "fk_conversation_user_id_active_session_id" FOREIGN KEY ("user_id", "active_session_id") REFERENCES "brew"."brew_session" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."conversation_message" ADD CONSTRAINT "fk_conversation_message_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."conversation_message" ADD CONSTRAINT "fk_conversation_message_user_id_conversation_id" FOREIGN KEY ("user_id", "conversation_id") REFERENCES "brew"."conversation" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."conversation_message" ADD CONSTRAINT "fk_conversation_message_inbox_id" FOREIGN KEY ("inbox_id") REFERENCES "brew"."telegram_inbox" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."conversation_message" ADD CONSTRAINT "fk_conversation_message_user_id_brew_plan_id" FOREIGN KEY ("user_id", "brew_plan_id") REFERENCES "brew"."brew_plan" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."conversation_message" ADD CONSTRAINT "fk_conversation_message_user_id_brew_session_id" FOREIGN KEY ("user_id", "brew_session_id") REFERENCES "brew"."brew_session" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."tool_execution" ADD CONSTRAINT "fk_tool_execution_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."tool_execution" ADD CONSTRAINT "fk_tool_execution_user_id_conversation_id" FOREIGN KEY ("user_id", "conversation_id") REFERENCES "brew"."conversation" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."tool_execution" ADD CONSTRAINT "fk_tool_execution_user_id_message_id" FOREIGN KEY ("user_id", "message_id") REFERENCES "brew"."conversation_message" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."tool_execution" ADD CONSTRAINT "fk_tool_execution_user_id_operation_id" FOREIGN KEY ("user_id", "operation_id") REFERENCES "brew"."domain_operation" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."notification" ADD CONSTRAINT "fk_notification_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."notification" ADD CONSTRAINT "fk_notification_user_id_brew_plan_id" FOREIGN KEY ("user_id", "brew_plan_id") REFERENCES "brew"."brew_plan" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."notification" ADD CONSTRAINT "fk_notification_user_id_brew_session_id" FOREIGN KEY ("user_id", "brew_session_id") REFERENCES "brew"."brew_session" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."notification" ADD CONSTRAINT "fk_notification_user_id_brew_session_id_step_id" FOREIGN KEY ("user_id", "brew_session_id", "step_id") REFERENCES "brew"."brew_session_step" ("user_id", "brew_session_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."notification" ADD CONSTRAINT "fk_notification_user_id_brew_plan_id_brew_session_id" FOREIGN KEY ("user_id", "brew_plan_id", "brew_session_id") REFERENCES "brew"."brew_session" ("user_id", "brew_plan_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."notification_delivery" ADD CONSTRAINT "fk_notification_delivery_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."notification_delivery" ADD CONSTRAINT "fk_notification_delivery_user_id_identity_id" FOREIGN KEY ("user_id", "identity_id") REFERENCES "brew"."user_identity" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."notification_delivery_item" ADD CONSTRAINT "fk_notification_delivery_item_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."notification_delivery_item" ADD CONSTRAINT "fk_notification_delivery_item_user_id_delivery_id" FOREIGN KEY ("user_id", "delivery_id") REFERENCES "brew"."notification_delivery" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."notification_delivery_item" ADD CONSTRAINT "fk_notification_delivery_item_user_id_notification_id" FOREIGN KEY ("user_id", "notification_id") REFERENCES "brew"."notification" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."store_offer" ADD CONSTRAINT "fk_store_offer_store_id" FOREIGN KEY ("store_id") REFERENCES "brew"."store" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."store_offer" ADD CONSTRAINT "fk_store_offer_canonical_ingredient_id" FOREIGN KEY ("canonical_ingredient_id") REFERENCES "brew"."canonical_ingredient" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."store_offer_history" ADD CONSTRAINT "fk_store_offer_history_store_offer_id" FOREIGN KEY ("store_offer_id") REFERENCES "brew"."store_offer" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."store_delivery_rule" ADD CONSTRAINT "fk_store_delivery_rule_store_id" FOREIGN KEY ("store_id") REFERENCES "brew"."store" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."shopping_list" ADD CONSTRAINT "fk_shopping_list_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."shopping_list" ADD CONSTRAINT "fk_shopping_list_user_id_brew_plan_id" FOREIGN KEY ("user_id", "brew_plan_id") REFERENCES "brew"."brew_plan" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."shopping_list_item" ADD CONSTRAINT "fk_shopping_list_item_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."shopping_list_item" ADD CONSTRAINT "fk_shopping_list_item_user_id_shopping_list_id" FOREIGN KEY ("user_id", "shopping_list_id") REFERENCES "brew"."shopping_list" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."shopping_list_item" ADD CONSTRAINT "fk_shopping_list_item_canonical_ingredient_id" FOREIGN KEY ("canonical_ingredient_id") REFERENCES "brew"."canonical_ingredient" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."shopping_list_item" ADD CONSTRAINT "fk_shopping_list_item_store_offer_id" FOREIGN KEY ("store_offer_id") REFERENCES "brew"."store_offer" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."knowledge_document" ADD CONSTRAINT "fk_knowledge_document_id_current_version_id" FOREIGN KEY ("id", "current_version_id") REFERENCES "brew"."knowledge_document_version" ("document_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."knowledge_document_version" ADD CONSTRAINT "fk_knowledge_document_version_document_id" FOREIGN KEY ("document_id") REFERENCES "brew"."knowledge_document" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."knowledge_chunk" ADD CONSTRAINT "fk_knowledge_chunk_document_version_id" FOREIGN KEY ("document_version_id") REFERENCES "brew"."knowledge_document_version" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."answer_source" ADD CONSTRAINT "fk_answer_source_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."answer_source" ADD CONSTRAINT "fk_answer_source_user_id_message_id" FOREIGN KEY ("user_id", "message_id") REFERENCES "brew"."conversation_message" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."answer_source" ADD CONSTRAINT "fk_answer_source_document_version_id" FOREIGN KEY ("document_version_id") REFERENCES "brew"."knowledge_document_version" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."answer_source" ADD CONSTRAINT "fk_answer_source_document_version_id_chunk_id" FOREIGN KEY ("document_version_id", "chunk_id") REFERENCES "brew"."knowledge_chunk" ("document_version_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."recipe_share" ADD CONSTRAINT "fk_recipe_share_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."recipe_share" ADD CONSTRAINT "fk_recipe_share_user_id_recipe_id" FOREIGN KEY ("user_id", "recipe_id") REFERENCES "brew"."recipe" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."recipe_share" ADD CONSTRAINT "fk_recipe_share_user_id_recipe_id_recipe_version_id" FOREIGN KEY ("user_id", "recipe_id", "recipe_version_id") REFERENCES "brew"."recipe_version" ("user_id", "recipe_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_session_share" ADD CONSTRAINT "fk_brew_session_share_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_session_share" ADD CONSTRAINT "fk_brew_session_share_user_id_brew_session_id" FOREIGN KEY ("user_id", "brew_session_id") REFERENCES "brew"."brew_session" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."asset" ADD CONSTRAINT "fk_asset_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."asset" ADD CONSTRAINT "fk_asset_user_id_recipe_id" FOREIGN KEY ("user_id", "recipe_id") REFERENCES "brew"."recipe" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."asset" ADD CONSTRAINT "fk_asset_user_id_brew_session_id" FOREIGN KEY ("user_id", "brew_session_id") REFERENCES "brew"."brew_session" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_revision" ADD CONSTRAINT "fk_brew_plan_revision_user_id" FOREIGN KEY ("user_id") REFERENCES "brew"."app_user" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_revision" ADD CONSTRAINT "fk_brew_plan_revision_beer_style_id" FOREIGN KEY ("beer_style_id") REFERENCES "brew"."beer_style" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_revision" ADD CONSTRAINT "fk_brew_plan_revision_calculation_policy_id" FOREIGN KEY ("calculation_policy_id") REFERENCES "brew"."calculation_policy" ("id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_revision" ADD CONSTRAINT "fk_brew_plan_revision_user_id_operation_id" FOREIGN KEY ("user_id", "operation_id") REFERENCES "brew"."domain_operation" ("user_id", "id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
ALTER TABLE "brew"."brew_plan_revision" ADD CONSTRAINT "fk_brew_plan_revision_user_id_brew_plan_id_source__5ba23f42e2f8" FOREIGN KEY ("user_id", "brew_plan_id", "source_recipe_version_id") REFERENCES "brew"."brew_plan" ("user_id", "id", "source_recipe_version_id") MATCH SIMPLE ON UPDATE NO ACTION ON DELETE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE;
CREATE INDEX "ix_telegram_access_ref_changed_by_user_id" ON "brew"."telegram_access" USING btree ("changed_by_user_id");
CREATE INDEX "ix_domain_operation_pending" ON "brew"."domain_operation" USING btree ("user_id", "expires_at", "id") WHERE status = 'AwaitingConfirmation';
CREATE INDEX "ix_domain_operation_ref_user_id_source_message_id" ON "brew"."domain_operation" USING btree ("user_id", "source_message_id");
CREATE INDEX "ix_domain_operation_ref_user_id_confirmation_source_message_id" ON "brew"."domain_operation" USING btree ("user_id", "confirmation_source_message_id");
CREATE INDEX "ix_domain_operation_ref_user_id_target_plan_id" ON "brew"."domain_operation" USING btree ("user_id", "target_plan_id");
CREATE INDEX "ix_domain_operation_ref_user_id_target_session_id" ON "brew"."domain_operation" USING btree ("user_id", "target_session_id");
CREATE INDEX "ix_domain_operation_ref_user_id_candidate_recipe_version_id" ON "brew"."domain_operation" USING btree ("user_id", "candidate_recipe_version_id");
CREATE INDEX "ix_domain_operation_ref_user_id_candidate_measurem_51ad7b468ba9" ON "brew"."domain_operation" USING btree ("user_id", "candidate_measurement_revision_id");
CREATE INDEX "ix_domain_operation_ref_user_id_candidate_usage_revision_id" ON "brew"."domain_operation" USING btree ("user_id", "candidate_usage_revision_id");
CREATE INDEX "ix_operation_stock_line_ref_user_id_inventory_item_id" ON "brew"."operation_stock_line" USING btree ("user_id", "inventory_item_id");
CREATE INDEX "ix_operation_stock_line_ref_user_id_inventory_item_eb5f01fe7934" ON "brew"."operation_stock_line" USING btree ("user_id", "inventory_item_id", "existing_usage_id");
CREATE INDEX "ix_operation_stock_line_ref_user_id_inventory_item_743291d5bd01" ON "brew"."operation_stock_line" USING btree ("user_id", "inventory_item_id", "existing_transaction_id");
CREATE INDEX "ix_operation_plan_impact_ref_user_id_reservation_id" ON "brew"."operation_plan_impact" USING btree ("user_id", "reservation_id");
CREATE INDEX "ix_domain_audit_entity" ON "brew"."domain_audit" USING btree ("user_id", "entity_kind", "entity_id", "created_at", "id");
CREATE INDEX "ix_domain_audit_ref_user_id_operation_id" ON "brew"."domain_audit" USING btree ("user_id", "operation_id");
CREATE INDEX "ix_canonical_ingredient_name_prefix" ON "brew"."canonical_ingredient" USING btree (lower(name) text_pattern_ops);
CREATE INDEX "ix_canonical_ingredient_aliases" ON "brew"."canonical_ingredient" USING gin ("aliases");
CREATE INDEX "ix_canonical_ingredient_ref_parent_id" ON "brew"."canonical_ingredient" USING btree ("parent_id");
CREATE INDEX "ix_canonical_ingredient_tag_ref_tag_id" ON "brew"."canonical_ingredient_tag" USING btree ("tag_id");
CREATE INDEX "ix_beer_style_ref_source_document_version_id" ON "brew"."beer_style" USING btree ("source_document_version_id");
CREATE INDEX "ix_ingredient_reference_ref_source_document_version_id" ON "brew"."ingredient_reference" USING btree ("source_document_version_id");
CREATE INDEX "ix_calculation_policy_ref_source_document_version_id" ON "brew"."calculation_policy" USING btree ("source_document_version_id");
CREATE INDEX "ix_equipment_viewer" ON "brew"."equipment" USING btree ("user_id", "updated_at" DESC, "id") WHERE archived_at IS NULL;
CREATE INDEX "ix_equipment_performance_ref_user_id_equipment_id" ON "brew"."equipment_performance" USING btree ("user_id", "equipment_id");
CREATE INDEX "ix_equipment_performance_ref_user_id_decision_operation_id" ON "brew"."equipment_performance" USING btree ("user_id", "decision_operation_id");
CREATE INDEX "ix_equipment_performance_ref_user_id_equipment_id_power_id" ON "brew"."equipment_performance" USING btree ("user_id", "equipment_id", "power_id");
CREATE INDEX "ix_water_profile_ref_source_document_version_id" ON "brew"."water_profile" USING btree ("source_document_version_id");
CREATE INDEX "ix_recipe_viewer" ON "brew"."recipe" USING btree ("user_id", "updated_at" DESC, "id") WHERE archived_at IS NULL;
CREATE INDEX "ix_recipe_ref_copied_from_recipe_id" ON "brew"."recipe" USING btree ("copied_from_recipe_id");
CREATE INDEX "ix_recipe_version_ref_beer_style_id" ON "brew"."recipe_version" USING btree ("beer_style_id");
CREATE INDEX "ix_recipe_version_ref_calculation_policy_id" ON "brew"."recipe_version" USING btree ("calculation_policy_id");
CREATE INDEX "ix_recipe_version_ref_user_id_proposal_operation_id" ON "brew"."recipe_version" USING btree ("user_id", "proposal_operation_id");
CREATE INDEX "ix_recipe_version_ref_user_id_recipe_id_parent_version_id" ON "brew"."recipe_version" USING btree ("user_id", "recipe_id", "parent_version_id");
CREATE INDEX "ix_recipe_ingredient_ref_canonical_ingredient_id" ON "brew"."recipe_ingredient" USING btree ("canonical_ingredient_id");
CREATE INDEX "ix_recipe_step_ref_user_id_recipe_version_id_parent_step_id" ON "brew"."recipe_step" USING btree ("user_id", "recipe_version_id", "parent_step_id");
CREATE INDEX "ix_recipe_step_ref_user_id_recipe_version_id_ingredient_id" ON "brew"."recipe_step" USING btree ("user_id", "recipe_version_id", "ingredient_id");
CREATE INDEX "ix_brew_plan_viewer" ON "brew"."brew_plan" USING btree ("user_id", "status", "updated_at" DESC, "id") WHERE archived_at IS NULL;
CREATE INDEX "ix_brew_plan_schedule" ON "brew"."brew_plan" USING btree ("user_id", "scheduled_on" DESC, "scheduled_at" DESC, "id") WHERE status IN ('Draft', 'Planned');
CREATE INDEX "ix_brew_plan_ref_user_id_source_recipe_version_id" ON "brew"."brew_plan" USING btree ("user_id", "source_recipe_version_id");
CREATE INDEX "ix_brew_plan_ingredient_ref_canonical_ingredient_id" ON "brew"."brew_plan_ingredient" USING btree ("canonical_ingredient_id");
CREATE INDEX "ix_brew_plan_ingredient_ref_user_id_unmapped_package_id" ON "brew"."brew_plan_ingredient" USING btree ("user_id", "unmapped_package_id");
CREATE INDEX "ix_brew_plan_ingredient_ref_ingredient_reference_id" ON "brew"."brew_plan_ingredient" USING btree ("ingredient_reference_id");
CREATE INDEX "ix_brew_plan_ingredient_ref_user_id_brew_plan_id_p_dd320b58fae7" ON "brew"."brew_plan_ingredient" USING btree ("user_id", "brew_plan_id", "plan_revision_id", "source_recipe_version_id");
CREATE INDEX "ix_brew_plan_ingredient_ref_user_id_source_recipe__1c5545834d19" ON "brew"."brew_plan_ingredient" USING btree ("user_id", "source_recipe_version_id", "source_ingredient_id");
CREATE INDEX "ix_brew_plan_step_ref_user_id_brew_plan_id_plan_re_146763173cb0" ON "brew"."brew_plan_step" USING btree ("user_id", "brew_plan_id", "plan_revision_id", "source_recipe_version_id");
CREATE INDEX "ix_brew_plan_step_ref_user_id_source_recipe_versio_07e1661c2f6d" ON "brew"."brew_plan_step" USING btree ("user_id", "source_recipe_version_id", "source_step_id");
CREATE INDEX "ix_brew_plan_step_ref_user_id_brew_plan_id_plan_re_a3c696d9884c" ON "brew"."brew_plan_step" USING btree ("user_id", "brew_plan_id", "plan_revision_id", "parent_step_id");
CREATE INDEX "ix_brew_plan_step_ref_user_id_brew_plan_id_plan_re_c705b9c12283" ON "brew"."brew_plan_step" USING btree ("user_id", "brew_plan_id", "plan_revision_id", "ingredient_id");
CREATE INDEX "ix_brew_plan_equipment_ref_user_id_equipment_id" ON "brew"."brew_plan_equipment" USING btree ("user_id", "equipment_id");
CREATE INDEX "ix_brew_plan_equipment_ref_user_id_equipment_id_power_id" ON "brew"."brew_plan_equipment" USING btree ("user_id", "equipment_id", "power_id");
CREATE INDEX "ix_brew_plan_water_ref_user_id_water_profile_id" ON "brew"."brew_plan_water" USING btree ("user_id", "water_profile_id");
CREATE INDEX "ix_brew_plan_water_addition_ref_user_id_brew_plan__df63f9296ebd" ON "brew"."brew_plan_water_addition" USING btree ("user_id", "brew_plan_id", "plan_revision_id", "water_group_id");
CREATE INDEX "ix_inventory_item_active_canonical" ON "brew"."inventory_item" USING btree ("user_id", "canonical_ingredient_id", "initial_unit", "id") WHERE archived_at IS NULL;
CREATE INDEX "ix_inventory_item_open_choice" ON "brew"."inventory_item" USING btree ("user_id", "canonical_ingredient_id", "best_before", "opened_on", "id") WHERE archived_at IS NULL AND package_state = 'Open' AND current_amount > 0;
CREATE INDEX "ix_inventory_item_ref_canonical_ingredient_id" ON "brew"."inventory_item" USING btree ("canonical_ingredient_id");
CREATE INDEX "ix_inventory_item_ref_user_id_shopping_list_item_id" ON "brew"."inventory_item" USING btree ("user_id", "shopping_list_item_id");
CREATE INDEX "ix_inventory_valuation_ref_user_id_operation_id" ON "brew"."inventory_valuation" USING btree ("user_id", "operation_id");
CREATE INDEX "ix_inventory_transaction_history" ON "brew"."inventory_transaction" USING btree ("user_id", "inventory_item_id", "created_at" DESC, "id");
CREATE INDEX "ix_inventory_transaction_ref_user_id_inventory_ite_6a8e7e40f0c5" ON "brew"."inventory_transaction" USING btree ("user_id", "inventory_item_id", "correction_of_id");
CREATE INDEX "ix_inventory_reservation_active_requirement" ON "brew"."inventory_reservation" USING btree ("user_id", "canonical_ingredient_id", "required_unit", "brew_plan_id") WHERE status = 'Active';
CREATE INDEX "ix_inventory_reservation_active_package" ON "brew"."inventory_reservation" USING btree ("user_id", "inventory_item_id") WHERE status = 'Active' AND inventory_item_id IS NOT NULL;
CREATE INDEX "ix_inventory_reservation_ref_canonical_ingredient_id" ON "brew"."inventory_reservation" USING btree ("canonical_ingredient_id");
CREATE INDEX "ix_inventory_reservation_ref_user_id_inventory_item_id" ON "brew"."inventory_reservation" USING btree ("user_id", "inventory_item_id");
CREATE INDEX "ix_inventory_reservation_ref_user_id_brew_plan_id__b9eb6bf119b6" ON "brew"."inventory_reservation" USING btree ("user_id", "brew_plan_id", "plan_revision_id");
CREATE INDEX "ix_reservation_event_ref_user_id_reservation_id" ON "brew"."reservation_event" USING btree ("user_id", "reservation_id");
CREATE INDEX "ix_reservation_event_ref_user_id_operation_id" ON "brew"."reservation_event" USING btree ("user_id", "operation_id");
CREATE INDEX "ix_inventory_mapping_event_ref_user_id_inventory_item_id" ON "brew"."inventory_mapping_event" USING btree ("user_id", "inventory_item_id");
CREATE INDEX "ix_inventory_mapping_event_ref_old_canonical_id" ON "brew"."inventory_mapping_event" USING btree ("old_canonical_id");
CREATE INDEX "ix_inventory_mapping_event_ref_new_canonical_id" ON "brew"."inventory_mapping_event" USING btree ("new_canonical_id");
CREATE INDEX "ix_inventory_mapping_event_ref_user_id_operation_id" ON "brew"."inventory_mapping_event" USING btree ("user_id", "operation_id");
CREATE INDEX "ix_ingredient_stock_policy_ref_canonical_ingredient_id" ON "brew"."ingredient_stock_policy" USING btree ("canonical_ingredient_id");
CREATE INDEX "ix_brew_session_viewer" ON "brew"."brew_session" USING btree ("user_id", "status", "updated_at" DESC, "id") WHERE archived_at IS NULL;
CREATE INDEX "ix_brew_session_step_ref_user_id_brew_plan_id_plan_c72d2f6416e5" ON "brew"."brew_session_step" USING btree ("user_id", "brew_plan_id", "plan_revision_id", "brew_session_id");
CREATE INDEX "ix_brew_session_step_ref_user_id_brew_plan_id_plan_af72448b0c37" ON "brew"."brew_session_step" USING btree ("user_id", "brew_plan_id", "plan_revision_id", "plan_step_id");
CREATE INDEX "ix_brew_session_step_ref_user_id_brew_session_id_parent_step_id" ON "brew"."brew_session_step" USING btree ("user_id", "brew_session_id", "parent_step_id");
CREATE INDEX "ix_brew_ingredient_usage_ref_canonical_ingredient_id" ON "brew"."brew_ingredient_usage" USING btree ("canonical_ingredient_id");
CREATE INDEX "ix_brew_ingredient_usage_ref_user_id_brew_plan_id__ca72803e3ad9" ON "brew"."brew_ingredient_usage" USING btree ("user_id", "brew_plan_id", "plan_revision_id", "brew_session_id");
CREATE INDEX "ix_brew_ingredient_usage_ref_user_id_brew_plan_id__d59c6196197d" ON "brew"."brew_ingredient_usage" USING btree ("user_id", "brew_plan_id", "plan_revision_id", "plan_ingredient_id");
CREATE INDEX "ix_brew_usage_revision_ref_user_id_operation_id" ON "brew"."brew_usage_revision" USING btree ("user_id", "operation_id");
CREATE INDEX "ix_brew_usage_revision_ref_canonical_at_use_id" ON "brew"."brew_usage_revision" USING btree ("canonical_at_use_id");
CREATE INDEX "ix_brew_usage_revision_ref_user_id_valuation_id" ON "brew"."brew_usage_revision" USING btree ("user_id", "valuation_id");
CREATE INDEX "ix_brew_usage_revision_ref_user_id_brew_session_id_usage_id" ON "brew"."brew_usage_revision" USING btree ("user_id", "brew_session_id", "usage_id");
CREATE INDEX "ix_usage_ledger_allocation_ref_user_id_inventory_i_7bd855a1e5b1" ON "brew"."usage_ledger_allocation" USING btree ("user_id", "inventory_item_id", "usage_id");
CREATE INDEX "ix_usage_ledger_allocation_ref_user_id_inventory_i_2ed2897db46b" ON "brew"."usage_ledger_allocation" USING btree ("user_id", "inventory_item_id", "transaction_id");
CREATE INDEX "ix_usage_ledger_allocation_ref_user_id_inventory_i_f24d01c5338a" ON "brew"."usage_ledger_allocation" USING btree ("user_id", "inventory_item_id", "reverses_id");
CREATE INDEX "ix_measurement_revision_density_date" ON "brew"."measurement_revision" USING btree ("user_id", "brew_session_id", "observed_on", "created_at", "id");
CREATE INDEX "ix_measurement_revision_ref_user_id_operation_id" ON "brew"."measurement_revision" USING btree ("user_id", "operation_id");
CREATE INDEX "ix_measurement_revision_ref_user_id_device_id" ON "brew"."measurement_revision" USING btree ("user_id", "device_id");
CREATE INDEX "ix_measurement_revision_ref_user_id_brew_session_i_81879a9ebe26" ON "brew"."measurement_revision" USING btree ("user_id", "brew_session_id", "measurement_id");
CREATE INDEX "ix_measurement_revision_ref_user_id_brew_session_id_step_id" ON "brew"."measurement_revision" USING btree ("user_id", "brew_session_id", "step_id");
CREATE INDEX "ix_measurement_correction_ref_user_id_brew_session_52c4da34fb6c" ON "brew"."measurement_correction" USING btree ("user_id", "brew_session_id", "measurement_revision_id");
CREATE INDEX "ix_measurement_correction_ref_user_id_brew_session_5f0329e38105" ON "brew"."measurement_correction" USING btree ("user_id", "brew_session_id", "original_extract_revision_id");
CREATE INDEX "ix_brew_measurement_selection_ref_user_id_operation_id" ON "brew"."brew_measurement_selection" USING btree ("user_id", "operation_id");
CREATE INDEX "ix_brew_measurement_selection_ref_user_id_brew_ses_c141e32a3f95" ON "brew"."brew_measurement_selection" USING btree ("user_id", "brew_session_id", "measurement_id");
CREATE INDEX "ix_brew_calculation_ref_calculation_policy_id" ON "brew"."brew_calculation" USING btree ("calculation_policy_id");
CREATE INDEX "ix_brew_calculation_ref_user_id_brew_plan_id_plan__a220783fe2f5" ON "brew"."brew_calculation" USING btree ("user_id", "brew_plan_id", "plan_revision_id", "brew_session_id");
CREATE INDEX "ix_calculation_usage_input_ref_canonical_at_calculation_id" ON "brew"."calculation_usage_input" USING btree ("canonical_at_calculation_id");
CREATE INDEX "ix_calculation_usage_input_ref_ingredient_reference_id" ON "brew"."calculation_usage_input" USING btree ("ingredient_reference_id");
CREATE INDEX "ix_calculation_usage_input_ref_user_id_brew_sessio_97638b14ef29" ON "brew"."calculation_usage_input" USING btree ("user_id", "brew_session_id", "calculation_id");
CREATE INDEX "ix_calculation_usage_input_ref_user_id_brew_sessio_924a97dc7a55" ON "brew"."calculation_usage_input" USING btree ("user_id", "brew_session_id", "usage_revision_id");
CREATE INDEX "ix_calculation_measurement_input_ref_user_id_brew__299b30495c27" ON "brew"."calculation_measurement_input" USING btree ("user_id", "brew_session_id", "calculation_id");
CREATE INDEX "ix_calculation_measurement_input_ref_user_id_brew__9266b6b99589" ON "brew"."calculation_measurement_input" USING btree ("user_id", "brew_session_id", "measurement_revision_id");
CREATE INDEX "ix_calculation_measurement_input_ref_user_id_measu_df7285dbcf3b" ON "brew"."calculation_measurement_input" USING btree ("user_id", "measurement_revision_id", "correction_id");
CREATE INDEX "ix_brew_event_timeline" ON "brew"."brew_event" USING btree ("user_id", "brew_session_id", "created_at", "id");
CREATE INDEX "ix_brew_event_ref_user_id_operation_id" ON "brew"."brew_event" USING btree ("user_id", "operation_id");
CREATE INDEX "ix_brew_event_ref_user_id_brew_session_id_step_id" ON "brew"."brew_event" USING btree ("user_id", "brew_session_id", "step_id");
CREATE INDEX "ix_brew_event_ref_user_id_brew_session_id_usage_id" ON "brew"."brew_event" USING btree ("user_id", "brew_session_id", "usage_id");
CREATE INDEX "ix_brew_event_ref_user_id_brew_session_id_measurement_id" ON "brew"."brew_event" USING btree ("user_id", "brew_session_id", "measurement_id");
CREATE INDEX "ix_brew_equipment_use_occupied" ON "brew"."brew_equipment_use" USING btree ("user_id", "equipment_id", "started_at") WHERE ended_at IS NULL;
CREATE INDEX "ix_brew_equipment_use_ref_user_id_equipment_id" ON "brew"."brew_equipment_use" USING btree ("user_id", "equipment_id");
CREATE INDEX "ix_brew_equipment_use_ref_user_id_brew_plan_id_pla_05e5330dd066" ON "brew"."brew_equipment_use" USING btree ("user_id", "brew_plan_id", "plan_revision_id", "brew_session_id");
CREATE INDEX "ix_brew_equipment_use_ref_user_id_brew_plan_id_pla_fd4283992be3" ON "brew"."brew_equipment_use" USING btree ("user_id", "brew_plan_id", "plan_revision_id", "plan_equipment_id");
CREATE INDEX "ix_brew_equipment_use_ref_user_id_brew_session_id_end_event_id" ON "brew"."brew_equipment_use" USING btree ("user_id", "brew_session_id", "end_event_id");
CREATE INDEX "ix_packaging_entry_ref_user_id_brew_session_id" ON "brew"."packaging_entry" USING btree ("user_id", "brew_session_id");
CREATE INDEX "ix_packaging_entry_ref_user_id_operation_id" ON "brew"."packaging_entry" USING btree ("user_id", "operation_id");
CREATE INDEX "ix_telegram_inbox_work" ON "brew"."telegram_inbox" USING btree ("status", "lease_until", "created_at", "id");
CREATE INDEX "ix_telegram_inbox_ref_verified_user_id" ON "brew"."telegram_inbox" USING btree ("verified_user_id");
CREATE INDEX "ix_conversation_ref_user_id_identity_id" ON "brew"."conversation" USING btree ("user_id", "identity_id");
CREATE INDEX "ix_conversation_ref_user_id_active_plan_id" ON "brew"."conversation" USING btree ("user_id", "active_plan_id");
CREATE INDEX "ix_conversation_ref_user_id_active_session_id" ON "brew"."conversation" USING btree ("user_id", "active_session_id");
CREATE UNIQUE INDEX "ix_conversation_message_incoming_message" ON "brew"."conversation_message" USING btree ("bot_key", "chat_id", "telegram_message_id") WHERE role = 'User' AND telegram_message_id IS NOT NULL;
CREATE UNIQUE INDEX "ix_conversation_message_inbox" ON "brew"."conversation_message" USING btree ("inbox_id") WHERE inbox_id IS NOT NULL;
CREATE INDEX "ix_conversation_message_context" ON "brew"."conversation_message" USING btree ("user_id", "conversation_id", "created_at" DESC, "id");
CREATE INDEX "ix_conversation_message_ref_inbox_id" ON "brew"."conversation_message" USING btree ("inbox_id");
CREATE INDEX "ix_conversation_message_ref_user_id_brew_plan_id" ON "brew"."conversation_message" USING btree ("user_id", "brew_plan_id");
CREATE INDEX "ix_conversation_message_ref_user_id_brew_session_id" ON "brew"."conversation_message" USING btree ("user_id", "brew_session_id");
CREATE INDEX "ix_tool_execution_retention" ON "brew"."tool_execution" USING btree ("expires_at", "id");
CREATE INDEX "ix_tool_execution_ref_user_id_conversation_id" ON "brew"."tool_execution" USING btree ("user_id", "conversation_id");
CREATE INDEX "ix_tool_execution_ref_user_id_message_id" ON "brew"."tool_execution" USING btree ("user_id", "message_id");
CREATE INDEX "ix_tool_execution_ref_user_id_operation_id" ON "brew"."tool_execution" USING btree ("user_id", "operation_id");
CREATE INDEX "ix_notification_owner_due" ON "brew"."notification" USING btree ("user_id", "status", "planned_at", "id");
CREATE INDEX "ix_notification_due" ON "brew"."notification" USING btree ("planned_at", "id") WHERE status = 'Pending';
CREATE INDEX "ix_notification_ref_user_id_brew_plan_id" ON "brew"."notification" USING btree ("user_id", "brew_plan_id");
CREATE INDEX "ix_notification_ref_user_id_brew_session_id" ON "brew"."notification" USING btree ("user_id", "brew_session_id");
CREATE INDEX "ix_notification_ref_user_id_brew_session_id_step_id" ON "brew"."notification" USING btree ("user_id", "brew_session_id", "step_id");
CREATE INDEX "ix_notification_ref_user_id_brew_plan_id_brew_session_id" ON "brew"."notification" USING btree ("user_id", "brew_plan_id", "brew_session_id");
CREATE INDEX "ix_notification_delivery_work" ON "brew"."notification_delivery" USING btree ("not_before", "id") WHERE status IN ('Pending', 'Retry', 'InFlight');
CREATE INDEX "ix_notification_delivery_ref_user_id_identity_id" ON "brew"."notification_delivery" USING btree ("user_id", "identity_id");
CREATE INDEX "ix_notification_delivery_item_ref_user_id_notification_id" ON "brew"."notification_delivery_item" USING btree ("user_id", "notification_id");
CREATE UNIQUE INDEX "ix_store_offer_source_key" ON "brew"."store_offer" USING btree ("store_id", "source_key") WHERE source_key IS NOT NULL;
CREATE UNIQUE INDEX "ix_store_offer_active_url" ON "brew"."store_offer" USING btree ("store_id", "url") WHERE archived_at IS NULL;
CREATE INDEX "ix_store_offer_recommend" ON "brew"."store_offer" USING btree ("store_id", "canonical_ingredient_id", "in_stock", "id") WHERE archived_at IS NULL AND mapping_status = 'Mapped';
CREATE INDEX "ix_store_offer_name" ON "brew"."store_offer" USING btree ("store_id", lower(original_name) text_pattern_ops);
CREATE INDEX "ix_store_offer_ref_canonical_ingredient_id" ON "brew"."store_offer" USING btree ("canonical_ingredient_id");
CREATE INDEX "ix_store_offer_history_history" ON "brew"."store_offer_history" USING btree ("store_offer_id", "observed_at" DESC, "id");
CREATE INDEX "ix_store_delivery_rule_ref_store_id" ON "brew"."store_delivery_rule" USING btree ("store_id");
CREATE INDEX "ix_shopping_list_ref_user_id_brew_plan_id" ON "brew"."shopping_list" USING btree ("user_id", "brew_plan_id");
CREATE INDEX "ix_shopping_list_item_ref_user_id_shopping_list_id" ON "brew"."shopping_list_item" USING btree ("user_id", "shopping_list_id");
CREATE INDEX "ix_shopping_list_item_ref_canonical_ingredient_id" ON "brew"."shopping_list_item" USING btree ("canonical_ingredient_id");
CREATE INDEX "ix_shopping_list_item_ref_store_offer_id" ON "brew"."shopping_list_item" USING btree ("store_offer_id");
CREATE INDEX "ix_knowledge_chunk_search" ON "brew"."knowledge_chunk" USING gin ("search_text");
CREATE INDEX "ix_answer_source_retention" ON "brew"."answer_source" USING btree ("expires_at", "id");
CREATE INDEX "ix_answer_source_ref_document_version_id" ON "brew"."answer_source" USING btree ("document_version_id");
CREATE INDEX "ix_answer_source_ref_document_version_id_chunk_id" ON "brew"."answer_source" USING btree ("document_version_id", "chunk_id");
CREATE INDEX "ix_recipe_share_ref_user_id_recipe_id" ON "brew"."recipe_share" USING btree ("user_id", "recipe_id");
CREATE INDEX "ix_recipe_share_ref_user_id_recipe_id_recipe_version_id" ON "brew"."recipe_share" USING btree ("user_id", "recipe_id", "recipe_version_id");
CREATE INDEX "ix_brew_session_share_ref_user_id_brew_session_id" ON "brew"."brew_session_share" USING btree ("user_id", "brew_session_id");
CREATE INDEX "ix_asset_ref_user_id_recipe_id" ON "brew"."asset" USING btree ("user_id", "recipe_id");
CREATE INDEX "ix_asset_ref_user_id_brew_session_id" ON "brew"."asset" USING btree ("user_id", "brew_session_id");
CREATE INDEX "ix_brew_plan_revision_ref_beer_style_id" ON "brew"."brew_plan_revision" USING btree ("beer_style_id");
CREATE INDEX "ix_brew_plan_revision_ref_calculation_policy_id" ON "brew"."brew_plan_revision" USING btree ("calculation_policy_id");
CREATE INDEX "ix_brew_plan_revision_ref_user_id_operation_id" ON "brew"."brew_plan_revision" USING btree ("user_id", "operation_id");
CREATE INDEX "ix_brew_plan_revision_ref_user_id_brew_plan_id_sou_d0bf51e45611" ON "brew"."brew_plan_revision" USING btree ("user_id", "brew_plan_id", "source_recipe_version_id");
""""
        );
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """"
ALTER TABLE "brew"."user_identity" DROP CONSTRAINT "fk_user_identity_user_id";
ALTER TABLE "brew"."telegram_access" DROP CONSTRAINT "fk_telegram_access_changed_by_user_id";
ALTER TABLE "brew"."api_session" DROP CONSTRAINT "fk_api_session_user_id";
ALTER TABLE "brew"."user_settings" DROP CONSTRAINT "fk_user_settings_user_id";
ALTER TABLE "brew"."user_settings" DROP CONSTRAINT "fk_user_settings_user_id_default_density_device_id";
ALTER TABLE "brew"."domain_operation" DROP CONSTRAINT "fk_domain_operation_user_id";
ALTER TABLE "brew"."domain_operation" DROP CONSTRAINT "fk_domain_operation_user_id_source_message_id";
ALTER TABLE "brew"."domain_operation" DROP CONSTRAINT "fk_domain_operation_user_id_confirmation_source_message_id";
ALTER TABLE "brew"."domain_operation" DROP CONSTRAINT "fk_domain_operation_user_id_target_plan_id";
ALTER TABLE "brew"."domain_operation" DROP CONSTRAINT "fk_domain_operation_user_id_target_session_id";
ALTER TABLE "brew"."domain_operation" DROP CONSTRAINT "fk_domain_operation_user_id_candidate_recipe_version_id";
ALTER TABLE "brew"."domain_operation" DROP CONSTRAINT "fk_domain_operation_user_id_candidate_measurement_revision_id";
ALTER TABLE "brew"."domain_operation" DROP CONSTRAINT "fk_domain_operation_user_id_candidate_usage_revision_id";
ALTER TABLE "brew"."operation_expectation" DROP CONSTRAINT "fk_operation_expectation_user_id";
ALTER TABLE "brew"."operation_expectation" DROP CONSTRAINT "fk_operation_expectation_user_id_operation_id";
ALTER TABLE "brew"."operation_stock_line" DROP CONSTRAINT "fk_operation_stock_line_user_id";
ALTER TABLE "brew"."operation_stock_line" DROP CONSTRAINT "fk_operation_stock_line_user_id_operation_id";
ALTER TABLE "brew"."operation_stock_line" DROP CONSTRAINT "fk_operation_stock_line_user_id_inventory_item_id";
ALTER TABLE "brew"."operation_stock_line" DROP CONSTRAINT "fk_operation_stock_line_user_id_inventory_item_id__a09514e30104";
ALTER TABLE "brew"."operation_stock_line" DROP CONSTRAINT "fk_operation_stock_line_user_id_inventory_item_id__7e01b4613dd7";
ALTER TABLE "brew"."operation_plan_impact" DROP CONSTRAINT "fk_operation_plan_impact_user_id";
ALTER TABLE "brew"."operation_plan_impact" DROP CONSTRAINT "fk_operation_plan_impact_user_id_operation_id";
ALTER TABLE "brew"."operation_plan_impact" DROP CONSTRAINT "fk_operation_plan_impact_user_id_reservation_id";
ALTER TABLE "brew"."domain_audit" DROP CONSTRAINT "fk_domain_audit_user_id";
ALTER TABLE "brew"."domain_audit" DROP CONSTRAINT "fk_domain_audit_user_id_operation_id";
ALTER TABLE "brew"."canonical_ingredient" DROP CONSTRAINT "fk_canonical_ingredient_parent_id";
ALTER TABLE "brew"."canonical_ingredient_tag" DROP CONSTRAINT "fk_canonical_ingredient_tag_canonical_ingredient_id";
ALTER TABLE "brew"."canonical_ingredient_tag" DROP CONSTRAINT "fk_canonical_ingredient_tag_tag_id";
ALTER TABLE "brew"."beer_style" DROP CONSTRAINT "fk_beer_style_source_document_version_id";
ALTER TABLE "brew"."ingredient_reference" DROP CONSTRAINT "fk_ingredient_reference_canonical_ingredient_id";
ALTER TABLE "brew"."ingredient_reference" DROP CONSTRAINT "fk_ingredient_reference_source_document_version_id";
ALTER TABLE "brew"."calculation_policy" DROP CONSTRAINT "fk_calculation_policy_source_document_version_id";
ALTER TABLE "brew"."equipment" DROP CONSTRAINT "fk_equipment_user_id";
ALTER TABLE "brew"."equipment_power" DROP CONSTRAINT "fk_equipment_power_user_id";
ALTER TABLE "brew"."equipment_power" DROP CONSTRAINT "fk_equipment_power_user_id_equipment_id";
ALTER TABLE "brew"."equipment_performance" DROP CONSTRAINT "fk_equipment_performance_user_id";
ALTER TABLE "brew"."equipment_performance" DROP CONSTRAINT "fk_equipment_performance_user_id_equipment_id";
ALTER TABLE "brew"."equipment_performance" DROP CONSTRAINT "fk_equipment_performance_user_id_decision_operation_id";
ALTER TABLE "brew"."equipment_performance" DROP CONSTRAINT "fk_equipment_performance_user_id_equipment_id_power_id";
ALTER TABLE "brew"."measurement_device" DROP CONSTRAINT "fk_measurement_device_user_id";
ALTER TABLE "brew"."measurement_device" DROP CONSTRAINT "fk_measurement_device_user_id_equipment_id";
ALTER TABLE "brew"."water_profile" DROP CONSTRAINT "fk_water_profile_user_id";
ALTER TABLE "brew"."water_profile" DROP CONSTRAINT "fk_water_profile_source_document_version_id";
ALTER TABLE "brew"."recipe" DROP CONSTRAINT "fk_recipe_user_id";
ALTER TABLE "brew"."recipe" DROP CONSTRAINT "fk_recipe_copied_from_recipe_id";
ALTER TABLE "brew"."recipe" DROP CONSTRAINT "fk_recipe_user_id_id_current_version_id";
ALTER TABLE "brew"."recipe_version" DROP CONSTRAINT "fk_recipe_version_user_id";
ALTER TABLE "brew"."recipe_version" DROP CONSTRAINT "fk_recipe_version_user_id_recipe_id";
ALTER TABLE "brew"."recipe_version" DROP CONSTRAINT "fk_recipe_version_beer_style_id";
ALTER TABLE "brew"."recipe_version" DROP CONSTRAINT "fk_recipe_version_calculation_policy_id";
ALTER TABLE "brew"."recipe_version" DROP CONSTRAINT "fk_recipe_version_user_id_proposal_operation_id";
ALTER TABLE "brew"."recipe_version" DROP CONSTRAINT "fk_recipe_version_user_id_recipe_id_parent_version_id";
ALTER TABLE "brew"."recipe_ingredient" DROP CONSTRAINT "fk_recipe_ingredient_user_id";
ALTER TABLE "brew"."recipe_ingredient" DROP CONSTRAINT "fk_recipe_ingredient_user_id_recipe_version_id";
ALTER TABLE "brew"."recipe_ingredient" DROP CONSTRAINT "fk_recipe_ingredient_canonical_ingredient_id";
ALTER TABLE "brew"."recipe_step" DROP CONSTRAINT "fk_recipe_step_user_id";
ALTER TABLE "brew"."recipe_step" DROP CONSTRAINT "fk_recipe_step_user_id_recipe_version_id";
ALTER TABLE "brew"."recipe_step" DROP CONSTRAINT "fk_recipe_step_user_id_recipe_version_id_parent_step_id";
ALTER TABLE "brew"."recipe_step" DROP CONSTRAINT "fk_recipe_step_user_id_recipe_version_id_ingredient_id";
ALTER TABLE "brew"."brew_plan" DROP CONSTRAINT "fk_brew_plan_user_id";
ALTER TABLE "brew"."brew_plan" DROP CONSTRAINT "fk_brew_plan_user_id_source_recipe_version_id";
ALTER TABLE "brew"."brew_plan" DROP CONSTRAINT "fk_brew_plan_user_id_id_current_revision_id";
ALTER TABLE "brew"."brew_plan" DROP CONSTRAINT "fk_brew_plan_user_id_id_frozen_revision_id";
ALTER TABLE "brew"."brew_plan" DROP CONSTRAINT "fk_brew_plan_user_id_id_current_revision_id_curren_260c84b9b1d7";
ALTER TABLE "brew"."brew_plan_ingredient" DROP CONSTRAINT "fk_brew_plan_ingredient_user_id";
ALTER TABLE "brew"."brew_plan_ingredient" DROP CONSTRAINT "fk_brew_plan_ingredient_canonical_ingredient_id";
ALTER TABLE "brew"."brew_plan_ingredient" DROP CONSTRAINT "fk_brew_plan_ingredient_user_id_unmapped_package_id";
ALTER TABLE "brew"."brew_plan_ingredient" DROP CONSTRAINT "fk_brew_plan_ingredient_ingredient_reference_id";
ALTER TABLE "brew"."brew_plan_ingredient" DROP CONSTRAINT "fk_brew_plan_ingredient_user_id_brew_plan_id_plan__376f8636a9a1";
ALTER TABLE "brew"."brew_plan_ingredient" DROP CONSTRAINT "fk_brew_plan_ingredient_user_id_source_recipe_vers_4cd3a171460f";
ALTER TABLE "brew"."brew_plan_step" DROP CONSTRAINT "fk_brew_plan_step_user_id";
ALTER TABLE "brew"."brew_plan_step" DROP CONSTRAINT "fk_brew_plan_step_user_id_brew_plan_id_plan_revisi_625dcf84d1f1";
ALTER TABLE "brew"."brew_plan_step" DROP CONSTRAINT "fk_brew_plan_step_user_id_source_recipe_version_id_98cdc871d28d";
ALTER TABLE "brew"."brew_plan_step" DROP CONSTRAINT "fk_brew_plan_step_user_id_brew_plan_id_plan_revisi_3846fe191a3f";
ALTER TABLE "brew"."brew_plan_step" DROP CONSTRAINT "fk_brew_plan_step_user_id_brew_plan_id_plan_revisi_3f6506d147b0";
ALTER TABLE "brew"."brew_plan_equipment" DROP CONSTRAINT "fk_brew_plan_equipment_user_id";
ALTER TABLE "brew"."brew_plan_equipment" DROP CONSTRAINT "fk_brew_plan_equipment_user_id_brew_plan_id";
ALTER TABLE "brew"."brew_plan_equipment" DROP CONSTRAINT "fk_brew_plan_equipment_user_id_equipment_id";
ALTER TABLE "brew"."brew_plan_equipment" DROP CONSTRAINT "fk_brew_plan_equipment_user_id_brew_plan_id_plan_revision_id";
ALTER TABLE "brew"."brew_plan_equipment" DROP CONSTRAINT "fk_brew_plan_equipment_user_id_equipment_id_power_id";
ALTER TABLE "brew"."brew_plan_water" DROP CONSTRAINT "fk_brew_plan_water_user_id";
ALTER TABLE "brew"."brew_plan_water" DROP CONSTRAINT "fk_brew_plan_water_user_id_brew_plan_id";
ALTER TABLE "brew"."brew_plan_water" DROP CONSTRAINT "fk_brew_plan_water_user_id_water_profile_id";
ALTER TABLE "brew"."brew_plan_water" DROP CONSTRAINT "fk_brew_plan_water_user_id_brew_plan_id_plan_revision_id";
ALTER TABLE "brew"."brew_plan_water_addition" DROP CONSTRAINT "fk_brew_plan_water_addition_user_id";
ALTER TABLE "brew"."brew_plan_water_addition" DROP CONSTRAINT "fk_brew_plan_water_addition_user_id_brew_plan_id_p_56f639919c91";
ALTER TABLE "brew"."brew_plan_water_addition" DROP CONSTRAINT "fk_brew_plan_water_addition_user_id_brew_plan_id_p_27900523c768";
ALTER TABLE "brew"."brew_plan_water_addition" DROP CONSTRAINT "fk_brew_plan_water_addition_user_id_brew_plan_id_p_230e9729c2d6";
ALTER TABLE "brew"."inventory_item" DROP CONSTRAINT "fk_inventory_item_user_id";
ALTER TABLE "brew"."inventory_item" DROP CONSTRAINT "fk_inventory_item_canonical_ingredient_id";
ALTER TABLE "brew"."inventory_item" DROP CONSTRAINT "fk_inventory_item_user_id_shopping_list_item_id";
ALTER TABLE "brew"."inventory_item" DROP CONSTRAINT "fk_inventory_item_user_id_id_current_valuation_id";
ALTER TABLE "brew"."inventory_valuation" DROP CONSTRAINT "fk_inventory_valuation_user_id";
ALTER TABLE "brew"."inventory_valuation" DROP CONSTRAINT "fk_inventory_valuation_user_id_inventory_item_id";
ALTER TABLE "brew"."inventory_valuation" DROP CONSTRAINT "fk_inventory_valuation_user_id_operation_id";
ALTER TABLE "brew"."inventory_transaction" DROP CONSTRAINT "fk_inventory_transaction_user_id";
ALTER TABLE "brew"."inventory_transaction" DROP CONSTRAINT "fk_inventory_transaction_user_id_inventory_item_id";
ALTER TABLE "brew"."inventory_transaction" DROP CONSTRAINT "fk_inventory_transaction_user_id_operation_id";
ALTER TABLE "brew"."inventory_transaction" DROP CONSTRAINT "fk_inventory_transaction_user_id_inventory_item_id_d11e0dfda39b";
ALTER TABLE "brew"."inventory_reservation" DROP CONSTRAINT "fk_inventory_reservation_user_id";
ALTER TABLE "brew"."inventory_reservation" DROP CONSTRAINT "fk_inventory_reservation_canonical_ingredient_id";
ALTER TABLE "brew"."inventory_reservation" DROP CONSTRAINT "fk_inventory_reservation_user_id_inventory_item_id";
ALTER TABLE "brew"."inventory_reservation" DROP CONSTRAINT "fk_inventory_reservation_user_id_brew_plan_id_plan_revision_id";
ALTER TABLE "brew"."inventory_reservation" DROP CONSTRAINT "fk_inventory_reservation_user_id_brew_plan_id_plan_e84eb1875763";
ALTER TABLE "brew"."reservation_event" DROP CONSTRAINT "fk_reservation_event_user_id";
ALTER TABLE "brew"."reservation_event" DROP CONSTRAINT "fk_reservation_event_user_id_reservation_id";
ALTER TABLE "brew"."reservation_event" DROP CONSTRAINT "fk_reservation_event_user_id_operation_id";
ALTER TABLE "brew"."inventory_mapping_event" DROP CONSTRAINT "fk_inventory_mapping_event_user_id";
ALTER TABLE "brew"."inventory_mapping_event" DROP CONSTRAINT "fk_inventory_mapping_event_user_id_inventory_item_id";
ALTER TABLE "brew"."inventory_mapping_event" DROP CONSTRAINT "fk_inventory_mapping_event_old_canonical_id";
ALTER TABLE "brew"."inventory_mapping_event" DROP CONSTRAINT "fk_inventory_mapping_event_new_canonical_id";
ALTER TABLE "brew"."inventory_mapping_event" DROP CONSTRAINT "fk_inventory_mapping_event_user_id_operation_id";
ALTER TABLE "brew"."ingredient_stock_policy" DROP CONSTRAINT "fk_ingredient_stock_policy_user_id";
ALTER TABLE "brew"."ingredient_stock_policy" DROP CONSTRAINT "fk_ingredient_stock_policy_canonical_ingredient_id";
ALTER TABLE "brew"."brew_session" DROP CONSTRAINT "fk_brew_session_user_id";
ALTER TABLE "brew"."brew_session" DROP CONSTRAINT "fk_brew_session_user_id_brew_plan_id";
ALTER TABLE "brew"."brew_session" DROP CONSTRAINT "fk_brew_session_user_id_brew_plan_id_plan_revision_id";
ALTER TABLE "brew"."brew_session" DROP CONSTRAINT "fk_brew_session_user_id_id_current_calculation_id";
ALTER TABLE "brew"."brew_session_step" DROP CONSTRAINT "fk_brew_session_step_user_id";
ALTER TABLE "brew"."brew_session_step" DROP CONSTRAINT "fk_brew_session_step_user_id_brew_plan_id_plan_rev_7e843b744d38";
ALTER TABLE "brew"."brew_session_step" DROP CONSTRAINT "fk_brew_session_step_user_id_brew_plan_id_plan_rev_16a4c02beda6";
ALTER TABLE "brew"."brew_session_step" DROP CONSTRAINT "fk_brew_session_step_user_id_brew_session_id_parent_step_id";
ALTER TABLE "brew"."brew_ingredient_usage" DROP CONSTRAINT "fk_brew_ingredient_usage_user_id";
ALTER TABLE "brew"."brew_ingredient_usage" DROP CONSTRAINT "fk_brew_ingredient_usage_user_id_inventory_item_id";
ALTER TABLE "brew"."brew_ingredient_usage" DROP CONSTRAINT "fk_brew_ingredient_usage_canonical_ingredient_id";
ALTER TABLE "brew"."brew_ingredient_usage" DROP CONSTRAINT "fk_brew_ingredient_usage_user_id_brew_plan_id_plan_655ce8d24388";
ALTER TABLE "brew"."brew_ingredient_usage" DROP CONSTRAINT "fk_brew_ingredient_usage_user_id_brew_plan_id_plan_e2d6ac20b527";
ALTER TABLE "brew"."brew_ingredient_usage" DROP CONSTRAINT "fk_brew_ingredient_usage_user_id_id_current_revision_id";
ALTER TABLE "brew"."brew_usage_revision" DROP CONSTRAINT "fk_brew_usage_revision_user_id";
ALTER TABLE "brew"."brew_usage_revision" DROP CONSTRAINT "fk_brew_usage_revision_user_id_operation_id";
ALTER TABLE "brew"."brew_usage_revision" DROP CONSTRAINT "fk_brew_usage_revision_canonical_at_use_id";
ALTER TABLE "brew"."brew_usage_revision" DROP CONSTRAINT "fk_brew_usage_revision_user_id_valuation_id";
ALTER TABLE "brew"."brew_usage_revision" DROP CONSTRAINT "fk_brew_usage_revision_user_id_brew_session_id_usage_id";
ALTER TABLE "brew"."usage_ledger_allocation" DROP CONSTRAINT "fk_usage_ledger_allocation_user_id";
ALTER TABLE "brew"."usage_ledger_allocation" DROP CONSTRAINT "fk_usage_ledger_allocation_user_id_operation_id";
ALTER TABLE "brew"."usage_ledger_allocation" DROP CONSTRAINT "fk_usage_ledger_allocation_user_id_inventory_item_id_usage_id";
ALTER TABLE "brew"."usage_ledger_allocation" DROP CONSTRAINT "fk_usage_ledger_allocation_user_id_inventory_item__d7681684108f";
ALTER TABLE "brew"."usage_ledger_allocation" DROP CONSTRAINT "fk_usage_ledger_allocation_user_id_inventory_item__8a225a3d3452";
ALTER TABLE "brew"."brew_measurement" DROP CONSTRAINT "fk_brew_measurement_user_id";
ALTER TABLE "brew"."brew_measurement" DROP CONSTRAINT "fk_brew_measurement_user_id_brew_session_id";
ALTER TABLE "brew"."brew_measurement" DROP CONSTRAINT "fk_brew_measurement_user_id_id_current_revision_id";
ALTER TABLE "brew"."measurement_revision" DROP CONSTRAINT "fk_measurement_revision_user_id";
ALTER TABLE "brew"."measurement_revision" DROP CONSTRAINT "fk_measurement_revision_user_id_operation_id";
ALTER TABLE "brew"."measurement_revision" DROP CONSTRAINT "fk_measurement_revision_user_id_device_id";
ALTER TABLE "brew"."measurement_revision" DROP CONSTRAINT "fk_measurement_revision_user_id_brew_session_id_measurement_id";
ALTER TABLE "brew"."measurement_revision" DROP CONSTRAINT "fk_measurement_revision_user_id_brew_session_id_step_id";
ALTER TABLE "brew"."measurement_correction" DROP CONSTRAINT "fk_measurement_correction_user_id";
ALTER TABLE "brew"."measurement_correction" DROP CONSTRAINT "fk_measurement_correction_user_id_brew_session_id__ba69d5f087ab";
ALTER TABLE "brew"."measurement_correction" DROP CONSTRAINT "fk_measurement_correction_user_id_brew_session_id__4fcdf2bf3286";
ALTER TABLE "brew"."brew_measurement_selection" DROP CONSTRAINT "fk_brew_measurement_selection_user_id";
ALTER TABLE "brew"."brew_measurement_selection" DROP CONSTRAINT "fk_brew_measurement_selection_user_id_operation_id";
ALTER TABLE "brew"."brew_measurement_selection" DROP CONSTRAINT "fk_brew_measurement_selection_user_id_brew_session_1b6c08fe1c95";
ALTER TABLE "brew"."brew_calculation" DROP CONSTRAINT "fk_brew_calculation_user_id";
ALTER TABLE "brew"."brew_calculation" DROP CONSTRAINT "fk_brew_calculation_user_id_brew_plan_id";
ALTER TABLE "brew"."brew_calculation" DROP CONSTRAINT "fk_brew_calculation_calculation_policy_id";
ALTER TABLE "brew"."brew_calculation" DROP CONSTRAINT "fk_brew_calculation_user_id_brew_plan_id_plan_revision_id";
ALTER TABLE "brew"."brew_calculation" DROP CONSTRAINT "fk_brew_calculation_user_id_brew_plan_id_plan_revi_be37c80eb3b6";
ALTER TABLE "brew"."calculation_usage_input" DROP CONSTRAINT "fk_calculation_usage_input_user_id";
ALTER TABLE "brew"."calculation_usage_input" DROP CONSTRAINT "fk_calculation_usage_input_canonical_at_calculation_id";
ALTER TABLE "brew"."calculation_usage_input" DROP CONSTRAINT "fk_calculation_usage_input_ingredient_reference_id";
ALTER TABLE "brew"."calculation_usage_input" DROP CONSTRAINT "fk_calculation_usage_input_user_id_brew_session_id_409b50a1ad75";
ALTER TABLE "brew"."calculation_usage_input" DROP CONSTRAINT "fk_calculation_usage_input_user_id_brew_session_id_739b151de47c";
ALTER TABLE "brew"."calculation_measurement_input" DROP CONSTRAINT "fk_calculation_measurement_input_user_id";
ALTER TABLE "brew"."calculation_measurement_input" DROP CONSTRAINT "fk_calculation_measurement_input_user_id_brew_sess_76228d82ca43";
ALTER TABLE "brew"."calculation_measurement_input" DROP CONSTRAINT "fk_calculation_measurement_input_user_id_brew_sess_10d27cc78c7d";
ALTER TABLE "brew"."calculation_measurement_input" DROP CONSTRAINT "fk_calculation_measurement_input_user_id_measureme_9b917840b1c3";
ALTER TABLE "brew"."brew_event" DROP CONSTRAINT "fk_brew_event_user_id";
ALTER TABLE "brew"."brew_event" DROP CONSTRAINT "fk_brew_event_user_id_brew_session_id";
ALTER TABLE "brew"."brew_event" DROP CONSTRAINT "fk_brew_event_user_id_operation_id";
ALTER TABLE "brew"."brew_event" DROP CONSTRAINT "fk_brew_event_user_id_brew_session_id_step_id";
ALTER TABLE "brew"."brew_event" DROP CONSTRAINT "fk_brew_event_user_id_brew_session_id_usage_id";
ALTER TABLE "brew"."brew_event" DROP CONSTRAINT "fk_brew_event_user_id_brew_session_id_measurement_id";
ALTER TABLE "brew"."brew_equipment_use" DROP CONSTRAINT "fk_brew_equipment_use_user_id";
ALTER TABLE "brew"."brew_equipment_use" DROP CONSTRAINT "fk_brew_equipment_use_user_id_equipment_id";
ALTER TABLE "brew"."brew_equipment_use" DROP CONSTRAINT "fk_brew_equipment_use_user_id_brew_plan_id_plan_re_95c30e23ed4c";
ALTER TABLE "brew"."brew_equipment_use" DROP CONSTRAINT "fk_brew_equipment_use_user_id_brew_plan_id_plan_re_b2d4f5e07855";
ALTER TABLE "brew"."brew_equipment_use" DROP CONSTRAINT "fk_brew_equipment_use_user_id_brew_session_id_end_event_id";
ALTER TABLE "brew"."packaging_entry" DROP CONSTRAINT "fk_packaging_entry_user_id";
ALTER TABLE "brew"."packaging_entry" DROP CONSTRAINT "fk_packaging_entry_user_id_brew_session_id";
ALTER TABLE "brew"."packaging_entry" DROP CONSTRAINT "fk_packaging_entry_user_id_operation_id";
ALTER TABLE "brew"."telegram_inbox" DROP CONSTRAINT "fk_telegram_inbox_verified_user_id";
ALTER TABLE "brew"."conversation" DROP CONSTRAINT "fk_conversation_user_id";
ALTER TABLE "brew"."conversation" DROP CONSTRAINT "fk_conversation_user_id_identity_id";
ALTER TABLE "brew"."conversation" DROP CONSTRAINT "fk_conversation_user_id_active_plan_id";
ALTER TABLE "brew"."conversation" DROP CONSTRAINT "fk_conversation_user_id_active_session_id";
ALTER TABLE "brew"."conversation_message" DROP CONSTRAINT "fk_conversation_message_user_id";
ALTER TABLE "brew"."conversation_message" DROP CONSTRAINT "fk_conversation_message_user_id_conversation_id";
ALTER TABLE "brew"."conversation_message" DROP CONSTRAINT "fk_conversation_message_inbox_id";
ALTER TABLE "brew"."conversation_message" DROP CONSTRAINT "fk_conversation_message_user_id_brew_plan_id";
ALTER TABLE "brew"."conversation_message" DROP CONSTRAINT "fk_conversation_message_user_id_brew_session_id";
ALTER TABLE "brew"."tool_execution" DROP CONSTRAINT "fk_tool_execution_user_id";
ALTER TABLE "brew"."tool_execution" DROP CONSTRAINT "fk_tool_execution_user_id_conversation_id";
ALTER TABLE "brew"."tool_execution" DROP CONSTRAINT "fk_tool_execution_user_id_message_id";
ALTER TABLE "brew"."tool_execution" DROP CONSTRAINT "fk_tool_execution_user_id_operation_id";
ALTER TABLE "brew"."notification" DROP CONSTRAINT "fk_notification_user_id";
ALTER TABLE "brew"."notification" DROP CONSTRAINT "fk_notification_user_id_brew_plan_id";
ALTER TABLE "brew"."notification" DROP CONSTRAINT "fk_notification_user_id_brew_session_id";
ALTER TABLE "brew"."notification" DROP CONSTRAINT "fk_notification_user_id_brew_session_id_step_id";
ALTER TABLE "brew"."notification" DROP CONSTRAINT "fk_notification_user_id_brew_plan_id_brew_session_id";
ALTER TABLE "brew"."notification_delivery" DROP CONSTRAINT "fk_notification_delivery_user_id";
ALTER TABLE "brew"."notification_delivery" DROP CONSTRAINT "fk_notification_delivery_user_id_identity_id";
ALTER TABLE "brew"."notification_delivery_item" DROP CONSTRAINT "fk_notification_delivery_item_user_id";
ALTER TABLE "brew"."notification_delivery_item" DROP CONSTRAINT "fk_notification_delivery_item_user_id_delivery_id";
ALTER TABLE "brew"."notification_delivery_item" DROP CONSTRAINT "fk_notification_delivery_item_user_id_notification_id";
ALTER TABLE "brew"."store_offer" DROP CONSTRAINT "fk_store_offer_store_id";
ALTER TABLE "brew"."store_offer" DROP CONSTRAINT "fk_store_offer_canonical_ingredient_id";
ALTER TABLE "brew"."store_offer_history" DROP CONSTRAINT "fk_store_offer_history_store_offer_id";
ALTER TABLE "brew"."store_delivery_rule" DROP CONSTRAINT "fk_store_delivery_rule_store_id";
ALTER TABLE "brew"."shopping_list" DROP CONSTRAINT "fk_shopping_list_user_id";
ALTER TABLE "brew"."shopping_list" DROP CONSTRAINT "fk_shopping_list_user_id_brew_plan_id";
ALTER TABLE "brew"."shopping_list_item" DROP CONSTRAINT "fk_shopping_list_item_user_id";
ALTER TABLE "brew"."shopping_list_item" DROP CONSTRAINT "fk_shopping_list_item_user_id_shopping_list_id";
ALTER TABLE "brew"."shopping_list_item" DROP CONSTRAINT "fk_shopping_list_item_canonical_ingredient_id";
ALTER TABLE "brew"."shopping_list_item" DROP CONSTRAINT "fk_shopping_list_item_store_offer_id";
ALTER TABLE "brew"."knowledge_document" DROP CONSTRAINT "fk_knowledge_document_id_current_version_id";
ALTER TABLE "brew"."knowledge_document_version" DROP CONSTRAINT "fk_knowledge_document_version_document_id";
ALTER TABLE "brew"."knowledge_chunk" DROP CONSTRAINT "fk_knowledge_chunk_document_version_id";
ALTER TABLE "brew"."answer_source" DROP CONSTRAINT "fk_answer_source_user_id";
ALTER TABLE "brew"."answer_source" DROP CONSTRAINT "fk_answer_source_user_id_message_id";
ALTER TABLE "brew"."answer_source" DROP CONSTRAINT "fk_answer_source_document_version_id";
ALTER TABLE "brew"."answer_source" DROP CONSTRAINT "fk_answer_source_document_version_id_chunk_id";
ALTER TABLE "brew"."recipe_share" DROP CONSTRAINT "fk_recipe_share_user_id";
ALTER TABLE "brew"."recipe_share" DROP CONSTRAINT "fk_recipe_share_user_id_recipe_id";
ALTER TABLE "brew"."recipe_share" DROP CONSTRAINT "fk_recipe_share_user_id_recipe_id_recipe_version_id";
ALTER TABLE "brew"."brew_session_share" DROP CONSTRAINT "fk_brew_session_share_user_id";
ALTER TABLE "brew"."brew_session_share" DROP CONSTRAINT "fk_brew_session_share_user_id_brew_session_id";
ALTER TABLE "brew"."asset" DROP CONSTRAINT "fk_asset_user_id";
ALTER TABLE "brew"."asset" DROP CONSTRAINT "fk_asset_user_id_recipe_id";
ALTER TABLE "brew"."asset" DROP CONSTRAINT "fk_asset_user_id_brew_session_id";
ALTER TABLE "brew"."brew_plan_revision" DROP CONSTRAINT "fk_brew_plan_revision_user_id";
ALTER TABLE "brew"."brew_plan_revision" DROP CONSTRAINT "fk_brew_plan_revision_beer_style_id";
ALTER TABLE "brew"."brew_plan_revision" DROP CONSTRAINT "fk_brew_plan_revision_calculation_policy_id";
ALTER TABLE "brew"."brew_plan_revision" DROP CONSTRAINT "fk_brew_plan_revision_user_id_operation_id";
ALTER TABLE "brew"."brew_plan_revision" DROP CONSTRAINT "fk_brew_plan_revision_user_id_brew_plan_id_source__5ba23f42e2f8";
DROP TABLE "brew"."brew_plan_revision";
DROP TABLE "brew"."asset";
DROP TABLE "brew"."brew_session_share";
DROP TABLE "brew"."recipe_share";
DROP TABLE "brew"."answer_source";
DROP TABLE "brew"."knowledge_chunk";
DROP TABLE "brew"."knowledge_document_version";
DROP TABLE "brew"."knowledge_document";
DROP TABLE "brew"."shopping_list_item";
DROP TABLE "brew"."shopping_list";
DROP TABLE "brew"."store_delivery_rule";
DROP TABLE "brew"."store_offer_history";
DROP TABLE "brew"."store_offer";
DROP TABLE "brew"."store";
DROP TABLE "brew"."notification_delivery_item";
DROP TABLE "brew"."notification_delivery";
DROP TABLE "brew"."notification";
DROP TABLE "brew"."tool_execution";
DROP TABLE "brew"."conversation_message";
DROP TABLE "brew"."conversation";
DROP TABLE "brew"."telegram_inbox";
DROP TABLE "brew"."packaging_entry";
DROP TABLE "brew"."brew_equipment_use";
DROP TABLE "brew"."brew_event";
DROP TABLE "brew"."calculation_measurement_input";
DROP TABLE "brew"."calculation_usage_input";
DROP TABLE "brew"."brew_calculation";
DROP TABLE "brew"."brew_measurement_selection";
DROP TABLE "brew"."measurement_correction";
DROP TABLE "brew"."measurement_revision";
DROP TABLE "brew"."brew_measurement";
DROP TABLE "brew"."usage_ledger_allocation";
DROP TABLE "brew"."brew_usage_revision";
DROP TABLE "brew"."brew_ingredient_usage";
DROP TABLE "brew"."brew_session_step";
DROP TABLE "brew"."brew_session";
DROP TABLE "brew"."ingredient_stock_policy";
DROP TABLE "brew"."inventory_mapping_event";
DROP TABLE "brew"."reservation_event";
DROP TABLE "brew"."inventory_reservation";
DROP TABLE "brew"."inventory_transaction";
DROP TABLE "brew"."inventory_valuation";
DROP TABLE "brew"."inventory_item";
DROP TABLE "brew"."brew_plan_water_addition";
DROP TABLE "brew"."brew_plan_water";
DROP TABLE "brew"."brew_plan_equipment";
DROP TABLE "brew"."brew_plan_step";
DROP TABLE "brew"."brew_plan_ingredient";
DROP TABLE "brew"."brew_plan";
DROP TABLE "brew"."recipe_step";
DROP TABLE "brew"."recipe_ingredient";
DROP TABLE "brew"."recipe_version";
DROP TABLE "brew"."recipe";
DROP TABLE "brew"."water_profile";
DROP TABLE "brew"."measurement_device";
DROP TABLE "brew"."equipment_performance";
DROP TABLE "brew"."equipment_power";
DROP TABLE "brew"."equipment";
DROP TABLE "brew"."calculation_policy";
DROP TABLE "brew"."ingredient_reference";
DROP TABLE "brew"."beer_style";
DROP TABLE "brew"."canonical_ingredient_tag";
DROP TABLE "brew"."ingredient_tag";
DROP TABLE "brew"."canonical_ingredient";
DROP TABLE "brew"."domain_audit";
DROP TABLE "brew"."operation_plan_impact";
DROP TABLE "brew"."operation_stock_line";
DROP TABLE "brew"."operation_expectation";
DROP TABLE "brew"."domain_operation";
DROP TABLE "brew"."user_settings";
DROP TABLE "brew"."api_session";
DROP TABLE "brew"."telegram_access";
DROP TABLE "brew"."user_identity";
DROP TABLE "brew"."app_user";
DROP SCHEMA "brew";
""""
        );
    }
}

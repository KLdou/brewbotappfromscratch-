#!/usr/bin/env python3
"""Generate explicit EF Core row types and mappings from the frozen schema catalog."""
from __future__ import annotations

import argparse
import hashlib
import json
import keyword
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
CATALOG = ROOT / "docs/architecture/schema/catalog.json"
INFRA = ROOT / "server/src/BrewBotApp.Infrastructure/Persistence"
INITIAL_MIGRATION = INFRA / "Migrations/20261007192548_InitialFullSchema.cs"
MODULES = {
    "01-identity": "Identity", "02-dictionary": "Dictionary", "03-equipment-water": "EquipmentWater",
    "04-recipes-plans": "RecipesPlans", "05-inventory": "Inventory", "06-brewing": "Brewing",
    "07-communication": "Communication", "08-stores": "Stores", "09-knowledge-sharing": "KnowledgeSharing",
}
ALIASES = {
    ("operation_stock_line", "fk_operation_stock_line_user_id_inventory_item_id__a09514e30104"): ("user_id", "existing_usage_id", "user_id", "id"),
    ("usage_ledger_allocation", "fk_usage_ledger_allocation_user_id_inventory_item_id_usage_id"): ("user_id", "usage_id", "user_id", "id"),
    ("brew_session", "fk_brew_session_user_id_brew_plan_id_plan_revision_id"): ("user_id", "brew_plan_id", "user_id", "id"),
    ("brew_session", "fk_brew_session_user_id_id_current_calculation_id"): ("user_id", "current_calculation_id", "user_id", "id"),
    ("calculation_usage_input", "fk_calculation_usage_input_user_id_brew_session_id_409b50a1ad75"): ("user_id", "calculation_id", "user_id", "id"),
    ("calculation_measurement_input", "fk_calculation_measurement_input_user_id_brew_sess_76228d82ca43"): ("user_id", "calculation_id", "user_id", "id"),
}
SHARED_PHYSICAL_ALIASES = {
    ("brew_session", "fk_brew_session_user_id_brew_plan_id_plan_revision_id"),
}
PHYSICAL_ONLY_INDEXES = {
    ("canonical_ingredient", "ix_canonical_ingredient_name_prefix"): {
        "keys": ["lower(name) text_pattern_ops"], "method": "btree", "where": None, "unique": False,
    },
    ("store_offer", "ix_store_offer_name"): {
        "keys": ["store_id", "lower(original_name) text_pattern_ops"], "method": "btree", "where": None, "unique": False,
    },
}

def pascal(text: str) -> str:
    chunks = re.findall(r"[A-Za-z0-9]+", text)
    value = "".join(x[:1].upper() + x[1:] for x in chunks) or "Value"
    return ("_" + value) if keyword.iskeyword(value.lower()) else value

def row_name(table: dict) -> str:
    return pascal(table["name"]) + "Row"

def clr(col: dict) -> str:
    sql = col["type"].lower()
    typ = ("Guid" if sql == "uuid" else "long" if sql == "bigint" else "int" if sql == "integer" else
           "bool" if sql == "boolean" else "DateOnly" if sql == "date" else
           "DateTimeOffset" if sql == "timestamptz" else "decimal" if sql.startswith("numeric") else
           "string[]" if sql == "text[]" else "byte[]" if sql == "bytea" else
           "JsonDocument" if sql == "jsonb" else "NpgsqlTsVector" if sql == "tsvector" else "string")
    if col.get("nullable") and typ not in ("string", "string[]", "byte[]", "JsonDocument", "NpgsqlTsVector"):
        typ += "?"
    elif col.get("nullable"):
        typ += "?"
    return typ

def navs(tables: list[dict]) -> list[dict]:
    by_name = {t["name"]: t for t in tables}
    result = []
    for table in tables:
        for fk in table["fks"]:
            key = (table["name"], fk["name"])
            if key in ALIASES:
                runtime_fk, runtime_pk = ALIASES[key][:2], ALIASES[key][2:]
            else:
                runtime_fk, runtime_pk = tuple(fk["columns"]), tuple(fk["target"])
            target_fk_keys = set()
            for related in table["fks"]:
                related_alias = ALIASES.get((table["name"], related["name"]))
                related_runtime = tuple(related_alias[:2]) if related_alias else tuple(related["columns"])
                if related["table"] == fk["table"]:
                    target_fk_keys.add(related_runtime)
            role = "" if len(target_fk_keys) == 1 else "By" + pascal("_".join(runtime_fk))
            dependent_nav = pascal(fk["table"]) + role
            target = by_name[fk["table"]]
            unique_sets = [tuple(target["pk"])] + [tuple(u["columns"]) for u in target["unique"]]
            unique_sets += [tuple(i["keys"]) for i in target["indexes"] if i["unique"] and not i["where"]]
            dependent_unique_sets = [tuple(table["pk"])] + [tuple(u["columns"]) for u in table["unique"]]
            dependent_unique_sets += [tuple(i["keys"]) for i in table["indexes"] if i["unique"] and not i["where"]]
            inverse_one = tuple(runtime_fk) in dependent_unique_sets
            inverse_role = "" if len(target_fk_keys) == 1 else "By" + pascal("_".join(runtime_fk))
            collection = pascal(table["name"]) + inverse_role + ("Item" if inverse_one else "Items")
            column_nullable = {column["name"]: column["nullable"] for column in table["columns"]}
            result.append({"physical": fk, "dependent": table["name"], "principal": target["name"],
                           "dependent_type": row_name(table), "principal_type": row_name(target),
                           "dependent_navigation": dependent_nav, "principal_navigation": collection,
                           "runtime_fk": list(runtime_fk), "runtime_pk": list(runtime_pk),
                           "optional": any(column_nullable.get(column, False) for column in runtime_fk),
                           "inverse_cardinality": "one" if inverse_one else "many",
                           "alias_of": "runtime relationship represented by " + ",".join(runtime_fk) + " -> " + ",".join(runtime_pk) if key in SHARED_PHYSICAL_ALIASES else ""})
    # A physical alias can share one runtime navigation pair with an already-emitted relationship.
    seen = {}
    for nav in result:
        ident = (nav["dependent"], nav["principal"], tuple(nav["runtime_fk"]), tuple(nav["runtime_pk"]))
        nav["relationship_id"] = seen.setdefault(ident, "rel_" + re.sub(r"[^a-z0-9_]", "_", "_".join((nav["dependent"], nav["principal"], *nav["runtime_fk"]))))
    return result

def config_text(table: dict, all_tables: list[dict], manifest: list[dict]) -> str:
    entity, table_name = row_name(table), table["name"]
    lines = ["using Microsoft.EntityFrameworkCore;", "using Microsoft.EntityFrameworkCore.Metadata.Builders;"]
    lines += [f"using BrewBotApp.Infrastructure.Persistence.Models.{module};" for module in MODULES.values()]
    lines += ["", f"namespace BrewBotApp.Infrastructure.Persistence.Configurations.{MODULES[table['module']]};", "", f"public sealed class {entity}Configuration : IEntityTypeConfiguration<{entity}>", "{", f"    public void Configure(EntityTypeBuilder<{entity}> builder)", "    {", f'        builder.ToTable("{table_name}", "brew", table =>', "        {"]
    for check in table["checks"]:
        lines.append(f'            table.HasCheckConstraint("{check["name"]}", "{check["expression"]}");')
    pk = table["pk"]
    pk_expression = f"x.{pascal(pk[0])}" if len(pk) == 1 else "new { " + ", ".join(f"x.{pascal(col)}" for col in pk) + " }"
    lines += ["        });", f'        builder.HasKey(x => {pk_expression}).HasName("{pk_name(table_name)}");']
    columns_by_name = {c["name"]: c for c in table["columns"]}
    for c in table["columns"]:
        prop = pascal(c["name"])
        expression = f'builder.Property(x => x.{prop}).HasColumnName("{c["name"]}").HasColumnOrder({table["columns"].index(c)})'
        typ = c["type"].lower()
        if typ.startswith("numeric"):
            m = re.search(r"\((\d+),(\d+)\)", typ)
            if m: expression += f".HasPrecision({m.group(1)}, {m.group(2)})"
        elif typ.startswith("varchar"):
            m = re.search(r"\((\d+)\)", typ)
            if m: expression += f".HasMaxLength({m.group(1)})"
        elif typ.startswith("char"):
            m = re.search(r"\((\d+)\)", typ)
            if m: expression += f".HasColumnType(\"character({m.group(1)})\").HasMaxLength({m.group(1)})"
        elif typ == "tsvector":
            expression += '.HasColumnType("tsvector")'
        elif typ == "jsonb":
            expression += '.HasColumnType("jsonb")'
        elif typ == "text[]":
            expression += '.HasColumnType("text[]")'
        elif typ == "bytea":
            expression += '.HasColumnType("bytea")'
        elif typ == "timestamptz":
            expression += '.HasColumnType("timestamp with time zone")'
        if c.get("nullable"):
            expression += ".IsRequired(false)"
        else:
            expression += ".IsRequired()"
        if c.get("default") is not None:
            expression += f'.HasDefaultValueSql("{c["default"]}")'
            if typ == "boolean" and c["default"].lower() == "true":
                expression += ".HasSentinel(true)"
        if c.get("generated"):
            expression += f'.HasComputedColumnSql("{c["generated"]}", stored: true)'
        if c["name"] == "concurrency_version":
            expression += ".IsConcurrencyToken()"
        lines.append("        " + expression + ";")
    alternate_key_columns = {
        tuple(nav["runtime_pk"])
        for nav in manifest
        if nav["principal"] == table_name
        and not nav["alias_of"]
        and tuple(nav["runtime_pk"]) != tuple(table["pk"])
    }
    for uq in table["unique"]:
        # A physical UQ selected by a runtime FK is represented by EF's alternate key.
        # All other UQs remain ordinary unique indexes, including nullable/context keys.
        if tuple(uq["columns"]) in alternate_key_columns:
            columns = ", ".join(f'x.{pascal(col)}' for col in uq["columns"])
            key_expression = f'x.{pascal(uq["columns"][0])}' if len(uq["columns"]) == 1 else f'new {{ {columns} }}'
            lines.append(f'        builder.HasAlternateKey(x => {key_expression}).HasName("{uq["name"]}");')
            continue
        columns = ", ".join(f'x.{pascal(col)}' for col in uq["columns"])
        index_expression = f'x.{pascal(uq["columns"][0])}' if len(uq["columns"]) == 1 else f'new {{ {columns} }}'
        lines.append(f'        builder.HasIndex(x => {index_expression}, "{uq["name"]}").IsUnique().HasDatabaseName("{uq["name"]}");')
    for idx in table["indexes"]:
        cols = []
        descending = []
        for key in idx["keys"]:
            parts = key.split()
            cols.append('"' + parts[0] + '"' if "(" in parts[0] or parts[0].lower() == "lower" else '"' + parts[0] + '"')
            descending.append(len(parts) > 1 and parts[1].upper() == "DESC")
        # HasIndex(string[]) handles expression names and exact order; provider-specific method/opclass below.
        if any(expression_or_opclass(k) for k in idx["keys"]):
            # PostgreSQL expressions/opclasses have no faithful EF property index representation.
            # The physical-only declaration is listed in the navigation/schema manifest.
            continue
        names = ", ".join('"' + pascal(k.split()[0]).replace('"','\\"') + '"' for k in idx["keys"])
        expression = f'builder.HasIndex(new[] {{ {names} }}, "{idx["name"]}").HasDatabaseName("{idx["name"]}")'
        if idx["unique"]: expression += ".IsUnique()"
        if idx["where"]: expression += f'.HasFilter("{idx["where"]}")'
        if any(descending): expression += ".IsDescending(" + ", ".join(str(x).lower() for x in descending) + ")"
        if idx["method"] != "btree": expression += f'.HasMethod("{idx["method"]}")'
        lines.append("        " + expression + ";")
    for nav in manifest:
        if nav["dependent"] != table_name:
            continue
        if nav["alias_of"]:
            continue
        fkprops = ", ".join(f'"{pascal(k)}"' for k in nav["runtime_fk"])
        principal = ", ".join(f'"{pascal(k)}"' for k in nav["runtime_pk"])
        foreign_key_call = f'.HasForeignKey<{entity}>({fkprops})' if nav["inverse_cardinality"] == "one" else f'.HasForeignKey({fkprops})'
        principal_key_call = f'.HasPrincipalKey<{nav["principal_type"]}>({principal})' if nav["inverse_cardinality"] == "one" else f'.HasPrincipalKey({principal})'
        lines += [f'        builder.HasOne<{nav["principal_type"]}>(x => x.{nav["dependent_navigation"]})', f'            .With{ "One(x => x." + nav["principal_navigation"] + ")" if nav["inverse_cardinality"] == "one" else "Many(x => x." + nav["principal_navigation"] + ")" }', f'            {foreign_key_call}', f'            {principal_key_call}', f'            .HasConstraintName("{nav["physical"]["name"]}")', f'            .IsRequired({str(not nav["optional"]).lower()})', f'            .OnDelete(DeleteBehavior.{delete_behavior(nav["physical"]["on_delete"])});']
    lines += ["    }", "}", ""]
    return "\n".join(lines)

def delete_behavior(value: str) -> str:
    return {"RESTRICT": "Restrict", "CASCADE": "Cascade", "SET NULL": "SetNull", "NO ACTION": "NoAction"}.get(value.upper(), "NoAction")

def expression_or_opclass(key: str) -> bool:
    if "(" in key or ")" in key:
        return True
    return any(token.lower().endswith("_ops") for token in key.split()[1:])

def pk_name(table: str) -> str:
    name = "pk_" + table
    if len(name.encode()) <= 63: return name
    import hashlib
    return name[:50] + "_" + hashlib.sha256(name.encode()).hexdigest()[:12]

def quote_id(value: str) -> str:
    return '"' + value.replace('"', '""') + '"'

def render_physical_ddl(catalog: dict) -> tuple[str, str]:
    schema = catalog["schema"]
    tables = catalog["tables"]
    up = [f"CREATE SCHEMA {quote_id(schema)};"]
    for table in tables:
        definitions = []
        for col in table["columns"]:
            definition = f"{quote_id(col['name'])} {col['type']}"
            if col.get("generated"):
                definition += f" GENERATED ALWAYS AS ({col['generated']}) STORED"
            elif col.get("default") is not None:
                definition += f" DEFAULT {col['default']}"
            if not col["nullable"]:
                definition += " NOT NULL"
            definitions.append(definition)
        definitions.append(f"CONSTRAINT {quote_id(pk_name(table['name']))} PRIMARY KEY ({', '.join(quote_id(c) for c in table['pk'])})")
        for unique in table["unique"]:
            definitions.append(f"CONSTRAINT {quote_id(unique['name'])} UNIQUE ({', '.join(quote_id(c) for c in unique['columns'])})")
        for check in table["checks"]:
            definitions.append(f"CONSTRAINT {quote_id(check['name'])} CHECK ({check['expression']})")
        up.append(f"CREATE TABLE {quote_id(schema)}.{quote_id(table['name'])} (\n    " + ",\n    ".join(definitions) + "\n);")
    # Every relation is added only after all tables and candidate keys exist.
    for table in tables:
        for fk in table["fks"]:
            sql = (f"ALTER TABLE {quote_id(schema)}.{quote_id(table['name'])} ADD CONSTRAINT {quote_id(fk['name'])} "
                   f"FOREIGN KEY ({', '.join(quote_id(c) for c in fk['columns'])}) REFERENCES "
                   f"{quote_id(schema)}.{quote_id(fk['table'])} ({', '.join(quote_id(c) for c in fk['target'])}) "
                   f"MATCH {fk['match']} ON UPDATE {fk['on_update']} ON DELETE {fk['on_delete']}")
            sql += " DEFERRABLE INITIALLY DEFERRED" if fk["deferrable"] else " NOT DEFERRABLE INITIALLY IMMEDIATE"
            up.append(sql + ";")
    for table in tables:
        for index in table["indexes"]:
            keys = []
            for key in index["keys"]:
                if "(" in key or ")" in key:
                    keys.append(key)
                else:
                    parts = key.split()
                    keys.append(quote_id(parts[0]) + (" " + " ".join(parts[1:]) if len(parts) > 1 else ""))
            unique = "UNIQUE " if index["unique"] else ""
            sql = (f"CREATE {unique}INDEX {quote_id(index['name'])} ON {quote_id(schema)}.{quote_id(table['name'])} "
                   f"USING {index['method']} ({', '.join(keys)})")
            if index["where"]:
                sql += " WHERE " + index["where"]
            up.append(sql + ";")
    down = ([f"ALTER TABLE {quote_id(schema)}.{quote_id(table['name'])} DROP CONSTRAINT {quote_id(fk['name'])};"
             for table in tables for fk in table["fks"]]
            + [f"DROP TABLE {quote_id(schema)}.{quote_id(table['name'])};" for table in reversed(tables)]
            + [f"DROP SCHEMA {quote_id(schema)};"])
    return "\n".join(up), "\n".join(down)

def initial_migration_text(catalog: dict) -> bytes:
    up, down = render_physical_ddl(catalog)
    digest = hashlib.sha256(up.encode("utf-8")).hexdigest()
    if '""""' in up or '""""' in down:
        raise ValueError("Source DDL contains a C# raw string terminator")
    text = f'''using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BrewBotApp.Infrastructure.Persistence.Migrations;

/// <summary>Frozen physical schema declarations, generated from the reviewed source catalog.</summary>
public partial class InitialFullSchema : Migration
{{
    public const string PhysicalDdlSha256 = "{digest}";

    protected override void Up(MigrationBuilder migrationBuilder)
    {{
        migrationBuilder.Sql(""""\n{up}\n"""");
    }}

    protected override void Down(MigrationBuilder migrationBuilder)
    {{
        migrationBuilder.Sql(""""\n{down}\n"""");
    }}
}}
'''
    return text.encode("utf-8")

def render() -> dict[Path, bytes]:
    catalog = json.loads(CATALOG.read_text(encoding="utf-8"))
    tables = catalog["tables"]
    found_physical_only = {}
    for table in tables:
        for index in table["indexes"]:
            if any(expression_or_opclass(key) for key in index["keys"]):
                found_physical_only[(table["name"], index["name"])] = index
    if set(found_physical_only) != set(PHYSICAL_ONLY_INDEXES):
        raise ValueError(f"Expression/opclass indexes differ from the fixed allowlist: found={sorted(found_physical_only)}, allowed={sorted(PHYSICAL_ONLY_INDEXES)}")
    for key, index in found_physical_only.items():
        policy = PHYSICAL_ONLY_INDEXES[key]
        if any(index[field] != expected for field, expected in policy.items()):
            raise ValueError(f"Expression/opclass index {key[0]}/{key[1]} differs from its fixed physical-only definition")
    supported = {"uuid", "bigint", "integer", "boolean", "date", "timestamptz", "text", "text[]", "bytea", "jsonb", "tsvector"}
    for table in tables:
        for col in table["columns"]:
            typ = col["type"].lower()
            if not (typ in supported or typ.startswith("numeric(") or typ.startswith("varchar(") or typ.startswith("char(")):
                raise ValueError(f"Unsupported SQL type {typ} on {table['name']}.{col['name']}")
            if col.get("identity") or col.get("generated") not in (None, "to_tsvector('simple'::regconfig, text)"):
                raise ValueError(f"Unsupported generation construct on {table['name']}.{col['name']}")
    manifest = navs(tables)
    output: dict[Path, bytes] = {}
    for table in tables:
        module = MODULES[table["module"]]
        row = row_name(table)
        props = ["using System.Text.Json;", "using NpgsqlTypes;"]
        props += [f"using BrewBotApp.Infrastructure.Persistence.Models.{other};" for other in MODULES.values() if other != module]
        props += ["", f"namespace BrewBotApp.Infrastructure.Persistence.Models.{module};", "", f"public sealed class {row}", "{"]
        for col in table["columns"]:
            prop_type = clr(col)
            initializer = " = true;" if col["type"].lower() == "boolean" and col.get("default") == "true" else " = null!;" if prop_type in ("string", "string[]", "byte[]", "JsonDocument", "NpgsqlTsVector") else ""
            if prop_type.endswith("?"):
                initializer = ""
            props.append(f"    public {prop_type} {pascal(col['name'])} {{ get; set; }}{initializer}")
        for nav in manifest:
            if nav["dependent"] == table["name"]:
                nullable = "?" if nav["optional"] else ""
                initializer = "" if nav["optional"] else " = null!;"
                props.append(f"    public {nav['principal_type']}{nullable} {nav['dependent_navigation']} {{ get; set; }}{initializer}")
            if nav["principal"] == table["name"]:
                if nav["inverse_cardinality"] == "one":
                    props.append(f"    public {nav['dependent_type']}? {nav['principal_navigation']} {{ get; set; }}")
                else:
                    props.append(f"    public ICollection<{nav['dependent_type']}> {nav['principal_navigation']} {{ get; set; }} = new List<{nav['dependent_type']}>();")
        # Deduplicate a generated navigation property when physical aliases share one runtime relationship.
        deduped = []
        seen = set()
        for line in props:
            sig = line.strip().split(" {")[0]
            if " public " in line and sig in seen: continue
            if " public " in line: seen.add(sig)
            deduped.append(line)
        out = INFRA / "Models" / module / f"{row}.cs"
        output[out] = ("\n".join(deduped + ["}", ""])).encode("utf-8")
        config = INFRA / "Configurations" / module / f"{pascal(table['name'])}Configuration.cs"
        output[config] = config_text(table, tables, manifest).encode("utf-8")
    manifest_path = INFRA / "navigation-manifest.json"
    physical_only_indexes = [{"table": t["name"], **i,
                              "reason": "Expression/opclass index key is not faithfully representable by EF property indexes; preserved in the frozen initial migration and verified against PostgreSQL catalogs.",
                              "representation": "physical-only PostgreSQL index; exact name, keys, method, predicate, and uniqueness are verified by the live schema comparator"}
                             for t in tables for i in t["indexes"] if any(expression_or_opclass(k) for k in i["keys"])]
    output[manifest_path] = (json.dumps({"physicalForeignKeyCount": len(manifest), "runtimeRelationshipCount": len({x['relationship_id'] for x in manifest}), "physicalOnlyIndexes": physical_only_indexes, "relationships": manifest}, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    return output

def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--check", action="store_true")
    parser.add_argument("--freeze-initial-migration", action="store_true", help="Write the reviewed source catalog into the initial migration once")
    args = parser.parse_args()
    expected = render()
    if args.freeze_initial_migration:
        catalog = json.loads(CATALOG.read_text(encoding="utf-8"))
        INITIAL_MIGRATION.write_bytes(initial_migration_text(catalog))
        print(f"froze initial migration DDL to {INITIAL_MIGRATION.relative_to(ROOT)}")
    missing, stale = [], []
    for path, content in expected.items():
        if not path.exists() or path.read_bytes() != content:
            (stale if path.exists() else missing).append(path)
            if not args.check:
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(content)
    if args.check and (missing or stale):
        for path in missing: print(f"missing generated file: {path.relative_to(ROOT)}", file=sys.stderr)
        for path in stale: print(f"stale generated file: {path.relative_to(ROOT)}", file=sys.stderr)
        return 1
    print(f"verified {len(expected)} generated files" if args.check else f"generated {len(expected)} files")
    return 0

if __name__ == "__main__":
    raise SystemExit(main())

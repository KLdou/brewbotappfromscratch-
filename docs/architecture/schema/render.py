"""Rebuild/review the schema map using Python's standard library; no DB access."""

from __future__ import annotations

import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import textwrap
import time
from xml.sax.saxutils import escape
import xml.etree.ElementTree as ET

from catalog import MIGRATION_ID, MODULES, TABLES, catalog, name


ROOT = Path(__file__).resolve().parent


def validate():
    namespaces = set()
    for t in TABLES.values():
        columns = {c["name"]: c for c in t["columns"]}
        assert len(columns) == len(t["columns"]), (t["name"], "duplicate column")
        for identifier in [t["name"], *columns]:
            assert re.fullmatch(r"[a-z][a-z0-9_]*", identifier), identifier
            assert len(identifier.encode()) <= 63, identifier
        keys = [t["pk"]] + [u["columns"] for u in t["unique"]]
        for key in keys:
            assert key and set(key) <= columns.keys(), (t["name"], key)
        assert all(not columns[k]["nullable"] for k in t["pk"])
        if t["owned"]:
            assert columns["user_id"]["type"] == "uuid" and not columns["user_id"]["nullable"]
            assert any(f["table"] == "app_user" and f["columns"] == ["user_id"] for f in t["fks"])
        local_names = set()
        for item in t["unique"] + t["checks"] + t["fks"] + t["indexes"]:
            assert item["name"] not in local_names, (t["name"], "duplicate constraint/index", item["name"])
            local_names.add(item["name"])
            assert len(item["name"].encode()) <= 63
        for item in t["unique"] + t["indexes"]:
            assert item["name"] not in namespaces, item["name"]
            namespaces.add(item["name"])
        for f in t["fks"]:
            peer = TABLES[f["table"]]
            target = {c["name"]: c for c in peer["columns"]}
            assert set(f["columns"]) <= columns.keys(), (t["name"], f)
            assert set(f["target"]) <= target.keys(), (t["name"], f)
            assert len(f["columns"]) == len(f["target"])
            for a, b in zip(f["columns"], f["target"]):
                assert columns[a]["type"] == target[b]["type"], (t["name"], a, peer["name"], b)
            assert f["target"] in [peer["pk"]] + [u["columns"] for u in peer["unique"]], (t["name"], f)
            if t["owned"] and peer["owned"] and not f["cross_owner_exception"]:
                assert f["columns"][0] == f["target"][0] == "user_id", (t["name"], "owner bypass", f)
            assert f["on_delete"] == "RESTRICT", (t["name"], "unexpected delete cascade")
        for i in t["indexes"]:
            for key in i["keys"]:
                identifiers = re.findall(r"[a-z][a-z0-9_]*", key)
                assert all(k in columns or k in {"lower", "text_pattern_ops"} for k in identifiers), (t["name"], i)
    return {"tables": len(TABLES), "columns": sum(len(t["columns"]) for t in TABLES.values()),
            "foreign_keys": sum(len(t["fks"]) for t in TABLES.values()),
            "indexes": sum(len(t["indexes"]) for t in TABLES.values())}


def unit(c, t):
    key = c["name"]
    if "color_ebc" in key:
        return "EBC"
    if key in {"raw_value", "instrument_offset"}:
        return "raw_unit / instrument_offset_unit"
    if key == "corrected_value":
        return "corrected_unit"
    if key in {"amount_delta", "consumed_delta", "associate_amount", "requested_actual_amount"}:
        return "InventoryItem.initial_unit"
    if key == "current_amount":
        return "initial_unit"
    if key in {"reserved_amount", "fulfilled_amount"}:
        return "required_unit"
    if key in {"reserved_delta", "fulfilled_delta", "reserved_reduction", "resulting_deficit"}:
        return "InventoryReservation.required_unit"
    if key.endswith("amount"):
        candidate = key[:-6] + "unit"
        return candidate if any(x["name"] == candidate for x in t["columns"]) else "см. связанный объект"
    for ending, value in [("_g_per_ml", "g/ml"), ("_ml_per_g", "ml/g"), ("_ml_per_hour", "ml/h"),
                          ("_c_per_second", "°C/s"), ("_brix", "°Brix"), ("_percent", "%"), ("_ppm", "ppm"),
                          ("_ml", "ml"), ("_c", "°C"), ("_seconds", "s")]:
        match = key.endswith(ending) or ending in {"_brix", "_percent"} and re.search(re.escape(ending) + r"_(min|max)$", key)
        if match and (c["type"].startswith("numeric") or ending == "_seconds"):
            return value
    if "price" in key or key.startswith("subtotal_"):
        return "currency / selected_currency"
    if key == "watts":
        return "W"
    if key == "size_bytes":
        return "bytes"
    if "ph" in key and c["type"].startswith("numeric"):
        return "pH"
    if key == "ibu" or "ibu_" in key or key.endswith("_ibu"):
        return "IBU"
    return "—"


def fmt(value):
    return "—" if value is None else "`" + str(value).replace("|", "\\|").replace("\n", " ") + "`"


def module_markdown(module):
    tables = [t for t in TABLES.values() if t["module"] == module]
    lines = [f"# {MODULES[module]}", "", f"Статус: **Реализована схема хранения**. Миграция: `{MIGRATION_ID}`. Сверка с PostgreSQL 18.6 пройдена; см. [свидетельство](../verification-actual-result-inputs-2026-12-15.md). Этап бизнес-функций остаётся отдельным.",
             "", "Сгенерировано из [catalog.py](../catalog.py); редактируйте исходное описание, затем запускайте render.py.",
             "", f"[Обзор карты](../../database-map.md) · [SVG для браузера](../svg/{module}.svg) · [Правила схемы](../../2026-10-07-database-design.md)", "",
             "В ER ниже показаны ключевые связи; полный состав колонок, составные FK и их действия перечислены в словаре.", "", "```mermaid", "erDiagram"]
    edges = set()
    for t in tables:
        for f in t["fks"]:
            if f["table"] == "app_user":
                continue
            optional = any(next(c["nullable"] for c in t["columns"] if c["name"] == key) for key in f["columns"])
            child_unique = any(set(k).issubset(f["columns"]) for k in [t["pk"]] + [u["columns"] for u in t["unique"]])
            edge = (f["table"], t["name"], optional, child_unique, f["columns"][-1])
            if edge not in edges:
                edges.add(edge)
                lines.append(f"    {f['table']} {'o|' if optional else '||'}--{'o|' if child_unique else 'o{'} {t['name']} : {f['columns'][-1]}")
    for t in tables:
        key_cols = set(t["pk"]) | {k for f in t["fks"] for k in f["columns"]}
        lines.append(f"    {t['name']} {{")
        for c in t["columns"]:
            if c["name"] in key_cols:
                marker = "PK" if c["name"] in t["pk"] else "FK" if any(c["name"] in f["columns"] for f in t["fks"]) else ""
                lines.append(f"        {re.sub(r'[^a-zA-Z0-9]', '_', c['type'])} {c['name']} {marker}")
        lines.append("    }")
    lines += ["```", ""]
    for t in tables:
        lines += [f"## {t['name']}", "", t["purpose"] + ".", "", f"Этап: {t['phase']}. Владелец: {'user_id' if t['owned'] else 'глобальные/инфраструктурные данные'}.", "",
                  "| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |",
                  "| --- | --- | --- | --- | --- | --- |"]
        for c in t["columns"]:
            default = "GENERATED: " + c["generated"] if c.get("generated") else c["default"]
            lines.append(f"| `{c['name']}` | `{c['type']}` | {'да' if c['nullable'] else 'нет'} | {fmt(default)} | {unit(c, t)} | {c['note'].replace('|', '/')} |")
        lines += ["", f"PK `{name('pk_' + t['name'])}`: `{', '.join(t['pk'])}`.", "", "Уникальные ограничения:", ""]
        lines += [f"- `{u['name']}`: `({', '.join(u['columns'])})`." for u in t["unique"]] or ["Нет дополнительных UNIQUE."]
        lines += ["", "Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):", ""]
        for f in t["fks"]:
            peer = TABLES[f["table"]]
            lines.append(f"- `{f['name']}`: `({', '.join(f['columns'])})` → [{f['table']}]({peer['module']}.md#{f['table']}) `({', '.join(f['target'])})`; `ON DELETE {f['on_delete']}`; "
                         + ("`DEFERRABLE INITIALLY DEFERRED`." if f["deferrable"] else "`NOT DEFERRABLE`."))
        if not t["fks"]:
            lines.append("Нет.")
        lines += ["", "CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):", ""]
        lines += [f"- `{c['name']}`: `{c['expression']}`." for c in t["checks"]] or ["Нет дополнительных CHECK."]
        lines += ["", "Индексы сверх автоматически создаваемых PK/UNIQUE:", ""]
        for i in t["indexes"]:
            lines.append(f"- `{i['name']}`: {'UNIQUE ' if i['unique'] else ''}{i['method']} `({', '.join(i['keys'])})`"
                         + (f" WHERE `{i['where']}`" if i["where"] else "") + f". {i['purpose']}.")
        if not t["indexes"]:
            lines.append("Нет; нужные пути покрыты PK/UNIQUE.")
        if t["rules"]:
            lines += ["", "Правила сервиса/истории:", ""] + ["- " + r for r in t["rules"]]
        lines.append("")
    return "\n".join(lines)


def svg_text(x, y, value, size=13, fill="#e2e8f0"):
    return f'<text x="{x}" y="{y}" font-size="{size}" fill="{fill}">{escape(value)}</text>'


def svg_begin(width, height, title):
    return [f'<svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{height}" viewBox="0 0 {width} {height}" role="img">',
            f"<title>{escape(title)}</title>", "<desc>Verified PostgreSQL persistence schema. Feature workflows remain a separate phase. Full dictionary is in neighboring Markdown.</desc>",
            '<defs><marker id="arrow" markerWidth="8" markerHeight="8" refX="7" refY="4" orient="auto"><path d="M0,0 L8,4 L0,8 Z" fill="#60a5fa"/></marker></defs>',
            '<rect width="100%" height="100%" fill="#0f172a"/>', '<g font-family="Consolas, monospace">']


def module_svg(module):
    local = [t for t in TABLES.values() if t["module"] == module]
    external = sorted({f["table"] for t in local for f in t["fks"] if f["table"] != "app_user" and TABLES[f["table"]]["module"] != module})
    cards, y = {}, 100
    for t in local:
        rows = ["PK: " + ", ".join(t["pk"]), f"{len(t['columns'])} columns; {len(t['checks'])} CHECK; {len(t['indexes'])} indexes; " + ("owner: user_id" if t["owned"] else "global/infrastructure")]
        for f in t["fks"]:
            if f["table"] != "app_user":
                rows += textwrap.wrap(", ".join(f["columns"]) + " -> " + f["table"] + "(" + ", ".join(f["target"]) + ")", width=115, subsequent_indent="    ")
        height = 60 + 18 * len(rows)
        cards[t["name"]] = (y, height, rows, False)
        y += height + 24
    if external:
        y += 32
    for peer in external:
        cards[peer] = (y, 68, ["external: " + MODULES[TABLES[peer]["module"]]], True)
        y += 88
    edges = sorted({(t["name"], f["table"]) for t in local for f in t["fks"] if f["table"] != "app_user"})
    width = 1180 + len(edges) * 5
    out = svg_begin(width, y + 20, MODULES[module])
    out += [svg_text(24, 35, MODULES[module], 20), svg_text(24, 63, "PERSISTENCE IMPLEMENTED / Реализована схема хранения · FK ON DELETE RESTRICT · all owned tables -> app_user", 12)]
    for n, (src, dst) in enumerate(edges):
        sy, dy, lane = cards[src][0] + 25, cards[dst][0] + 25, 1110 + n * 5
        if src == dst:
            dy += 22
        out.append(f'<path d="M1080,{sy} H{lane} V{dy} H1080" fill="none" stroke="#60a5fa" stroke-opacity="0.5" stroke-width="1.3" marker-end="url(#arrow)"/>')
    for key, (top, height, rows, ext) in cards.items():
        out.append(f'<rect x="24" y="{top}" width="1056" height="{height}" rx="6" fill="{"#172033" if ext else "#1e293b"}" stroke="{"#64748b" if ext else "#38bdf8"}"/>')
        out.append(svg_text(40, top + 25, key + (" [external]" if ext else ""), 16))
        for row, value in enumerate(rows):
            out.append(svg_text(40, top + 49 + row * 18, value, 12, "#cbd5e1"))
    out += ["</g>", "</svg>"]
    value = "\n".join(out) + "\n"
    ET.fromstring(value)
    return value


def overview_svg():
    positions = {key: (35 + i % 3 * 445, 110 + i // 3 * 190) for i, key in enumerate(MODULES)}
    out = svg_begin(1380, 735, "Карта базы данных: модули")
    out += [svg_text(35, 40, "BrewBot: verified PostgreSQL persistence / Проверенная схема хранения", 22),
            svg_text(35, 70, "Module overview; exact table FK graph and column dictionaries are in module files", 13)]
    edges = [("02-dictionary", "04-recipes-plans"), ("02-dictionary", "05-inventory"), ("02-dictionary", "08-stores"),
             ("03-equipment-water", "04-recipes-plans"), ("04-recipes-plans", "06-brewing"), ("05-inventory", "06-brewing"),
             ("06-brewing", "07-communication"), ("09-knowledge-sharing", "07-communication")]
    for a, b in edges:
        ax, ay = positions[a]
        bx, by = positions[b]
        out.append(f'<path d="M{ax+200},{ay+125} L{bx+200},{by}" fill="none" stroke="#60a5fa" stroke-opacity="0.45" stroke-width="2" marker-end="url(#arrow)"/>')
    for key, (x, y) in positions.items():
        out.append(f'<rect x="{x}" y="{y}" width="410" height="125" rx="8" fill="#1e293b" stroke="#38bdf8"/>')
        for row, value in enumerate(textwrap.wrap(MODULES[key], 32)):
            out.append(svg_text(x + 16, y + 28 + row * 22, value, 16))
        count = sum(t["module"] == key for t in TABLES.values())
        out.append(svg_text(x + 16, y + 99, f"{count} tables · {key}", 12, "#cbd5e1"))
    out += [svg_text(35, 710, f"{len(TABLES)} persistence tables verified against PostgreSQL 18.6; business features remain a separate phase", 13), "</g>", "</svg>"]
    value = "\n".join(out) + "\n"
    ET.fromstring(value)
    return value


def outputs():
    result = {ROOT / "catalog.json": json.dumps(catalog(), ensure_ascii=False, indent=2) + "\n"}
    register = ["# Реестр проверенной схемы хранения", "", f"Сгенерировано из catalog.py. Все {len(TABLES)} строк отмечены как реализованная схема хранения; migration = `{MIGRATION_ID}`; live catalog verification = true. Статус не означает готовность бизнес-функций.", "",
                "| Модуль | Таблицы | Колонки | FK | Индексы сверх PK/UQ | SVG |", "| --- | ---: | ---: | ---: | ---: | --- |"]
    for module, title in MODULES.items():
        tables = [t for t in TABLES.values() if t["module"] == module]
        register.append(f"| [{title}](modules/{module}.md) | {len(tables)} | {sum(len(t['columns']) for t in tables)} | {sum(len(t['fks']) for t in tables)} | {sum(len(t['indexes']) for t in tables)} | [SVG](svg/{module}.svg) |")
        result[ROOT / "modules" / (module + ".md")] = module_markdown(module)
        result[ROOT / "svg" / (module + ".svg")] = module_svg(module)
    register += ["", "| Таблица | Модуль / словарь | Этап | SHA-256 описания |", "| --- | --- | --- | --- |"]
    for t in TABLES.values():
        fingerprint = hashlib.sha256(json.dumps(t, sort_keys=True, ensure_ascii=False).encode()).hexdigest()
        register.append(f"| `{t['name']}` | [{MODULES[t['module']]}](modules/{t['module']}.md#{t['name']}) | {t['phase']} | `{fingerprint}` |")
    result[ROOT / "table-register.md"] = "\n".join(register) + "\n"
    result[ROOT / "svg" / "overview.svg"] = overview_svg()
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true", help="Validate and compare generated bytes without writing")
    args = parser.parse_args()
    started = time.perf_counter()
    stats = validate()
    generated = outputs()
    stale = []
    for path, value in generated.items():
        data = value.encode("utf-8")
        if args.check:
            if not path.exists() or path.read_bytes() != data:
                stale.append(str(path.relative_to(ROOT)))
        else:
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
    stats.update(files=len(generated), logical_processors=os.process_cpu_count(), concurrency=1,
                 elapsed_seconds=round(time.perf_counter() - started, 3), database_access=False)
    print(json.dumps(stats, ensure_ascii=False))
    if stale:
        raise SystemExit("Stale generated files: " + ", ".join(stale))


if __name__ == "__main__":
    main()

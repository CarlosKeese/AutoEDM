"""Gera o SDK local do Solid Edge (docs/sdk/) a partir do inventario do typelib.

Fonte: o api.json do ApiDump (scripts/ApiDump da skill solid-edge-com; padrao em
~/.solid-edge-com/api.json ou SOLID_EDGE_COM_DATA, ver tools/apiq.py), lido das type
libraries da SUA instalacao. As descricoes de tipos, membros e constantes sao os helpstrings que a
Siemens embute no typelib - o mesmo texto do campo "Description" do SDK online. O que o typelib NAO
traz (descricao de cada parametro, Remarks, exemplos, o Programmer's Guide) fica no link da pagina
oficial de cada membro, para consulta pontual.

Cada membro ganha tambem as NOTAS MEDIDAS do projeto: as linhas da skill solid-edge-com e da
MEMORIA_SOLID_EDGE_COM.md que citam `Tipo.Membro` - e onde moram as armadilhas que o SDK nao conta.

O resultado e gerado por maquina e NAO vai para o git (o repositorio e publico e o texto e da
Siemens): rode de novo em cada maquina/versao.

    python tools/build_sdk.py [--db <api.json>] [--out docs/sdk]

So biblioteca padrao (Python 3.8+).
"""
import argparse
import json
import os
import re
import shutil
import sys
from collections import defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(Path(__file__).resolve().parent))   # roda com -I: o apiq.py do lado nao entra sozinho
from apiq import inventory_dir, skill_dir  # noqa: E402  (acha a skill: clone vizinho, plugin instalado ou espelho)

SKILL = skill_dir()
SKILL_URL = "https://github.com/CarlosKeese/solid-edge-skills/blob/main/plugins/solid-edge-com/skills/solid-edge-com/"
DEFAULT_DB = inventory_dir() / "api.json"
DEFAULT_OUT = ROOT / "docs" / "sdk"
SIEMENS = "https://docs.sw.siemens.com/documentation/external/PL20211001099989437/en-US/api/"
PLUGINS_URL = "https://github.com/CarlosKeese/solid-edge-skills/blob/main/plugins/"
# Num clone do solid-edge-skills a skill fica em plugins/<plugin>/skills/<plugin>: as irmãs (desenho, molde, malha,
# add-in, movimento) estão do lado e também têm notas medidas. Na cópia instalada do plugin elas não existem.
FAMILY = SKILL.parents[2] if SKILL and SKILL.parent.name == "skills" and SKILL.parents[2].name == "plugins" else None
SIBLINGS = sorted(p for p in FAMILY.glob("*/skills/*/references/*.md") if SKILL not in p.parents) if FAMILY else []
NOTE_SOURCES = ([SKILL / "SKILL.md", *sorted((SKILL / "references").glob("*.md"))] if SKILL else []) + SIBLINGS + \
               [ROOT / "docs" / "MEMORIA_SOLID_EDGE_COM.md", ROOT / "docs" / "INTER-PART.md"]


def note_ref(src):
    """(texto, link) da fonte de uma nota: docs do AutoEDM por caminho relativo, skill pelo GitHub."""
    try:
        rel = src.relative_to(ROOT).as_posix()
        return rel, "../../../" + rel
    except ValueError:
        pass
    if SKILL in src.parents:
        rel = src.relative_to(SKILL).as_posix()
        return "solid-edge-com/" + rel, SKILL_URL + rel
    rel = src.relative_to(FAMILY).as_posix()          # <plugin>/skills/<plugin>/references/x.md
    parts = rel.split("/")
    return parts[0] + "/" + "/".join(parts[3:]), PLUGINS_URL + rel

KIND_PT = {"interface": "interface", "dispinterface": "objeto (dispinterface)", "coclass": "coclass",
           "enum": "enum", "record": "estrutura", "module": "modulo", "alias": "typedef", "union": "union"}


def md(text):
    return (text or "").replace("|", "\\|").replace("\r", " ").replace("\n", " ").strip()


def safe(name):
    return re.sub(r'[<>:"/\\|?*]', "_", name)


def signature(t, m):
    params = []
    for p in m.get("params") or []:
        flags = p.get("flags") or []
        direction = ",".join(f for f in ("in", "out") if f in flags) or "in"
        extra = [x for x, f in (("opt", "optional"), ("retval", "retval"), ("lcid", "lcid")) if f in flags]
        if p.get("default") is not None:
            extra.append("=" + json.dumps(p["default"], ensure_ascii=False))
        tag = f"[{direction}{' ' + ' '.join(extra) if extra else ''}]"
        params.append(f"{tag} {p.get('type')} {p.get('name')}")
    ret = m.get("effectiveReturns") or m.get("returns")
    return f"{t['name']}.{m['name']}({', '.join(params)}) -> {ret}"


QUALIFIED = re.compile(r"\b([A-Z_][A-Za-z0-9_]*)\.([A-Za-z_][A-Za-z0-9_]*)\b")
BARE = re.compile(r"`([A-Za-z_][A-Za-z0-9_]*)`")
SKIP_LINE = re.compile(r"apiq(\.py)?\b")   # exemplos de comando nao sao nota medida


def paragraph_mentions(lines, members_of):
    """Para cada linha de um paragrafo: os (Tipo, Membro) citados - qualificados (`Tipo.Membro`) ou
    so `Membro` em crase quando o paragrafo cita o Tipo (ex.: 'HoleData.ThreadTaperAngle ...;
    `BottomAngle` is degrees')."""
    types_here = set()
    for line in lines:
        types_here |= {tn for tn, _ in QUALIFIED.findall(line) if tn in members_of}
        types_here |= {tok for tok in BARE.findall(line) if tok in members_of}
    for line in lines:
        hits = {(tn, mn) for tn, mn in QUALIFIED.findall(line) if tn in members_of}
        for tok in BARE.findall(line):
            hits |= {(tn, tok) for tn in types_here if tok in members_of[tn]}
        yield line, hits


def iter_notes(src, members_of):
    """[(linha, secao, trecho, {(Tipo, Membro)})] de um arquivo de notas."""
    section, block, out = "", [], []

    def flush():
        for (n, sec, line), (_, hits) in zip(block, paragraph_mentions([b[2] for b in block], members_of)):
            if hits and not SKIP_LINE.search(line):
                out.append((n, sec, re.sub(r"\s+", " ", line.strip())[:220], hits))
        block.clear()

    for n, line in enumerate(src.read_text(encoding="utf-8", errors="replace").splitlines(), 1):
        if line.startswith("#"):
            flush()
            section = line.lstrip("#").strip()
        elif not line.strip():
            flush()
        else:
            block.append((n, section, line))
    flush()
    return out


def collect_notes(members_of):
    """(Tipo, Membro) -> [(arquivo relativo, linha, secao, trecho)]"""
    notes = defaultdict(list)
    for src in NOTE_SOURCES:
        if not src.exists():
            continue
        for n, sec, snippet, hits in iter_notes(src, members_of):
            for key in hits:
                notes[key].append((note_ref(src), n, sec, snippet))
    return notes


def merge_members(members):
    """Junta propget/propput/propputref do mesmo nome numa entrada so, na ordem do typelib."""
    order, by = [], {}
    for m in members:
        key = m["name"]
        if key not in by:
            by[key] = {"name": key, "variants": []}
            order.append(key)
        by[key]["variants"].append(m)
    out = []
    for key in order:
        e = by[key]
        kinds = {v.get("kind") for v in e["variants"]}
        if kinds <= {"method"}:
            e["label"] = "metodo"
        else:
            rw = []
            if "propget" in kinds:
                rw.append("leitura")
            if kinds & {"propput", "propputref"}:
                rw.append("escrita")
            e["label"] = "propriedade (" + "/".join(rw) + ")"
        e["doc"] = next((v.get("doc") for v in e["variants"] if v.get("doc")), None)
        out.append(e)
    return out


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--db", default=str(DEFAULT_DB))
    ap.add_argument("--out", default=str(DEFAULT_OUT))
    args = ap.parse_args()
    db_path, out = Path(args.db), Path(args.out)
    if not db_path.exists():
        sys.exit(f"build_sdk: nao achei {db_path} - rode antes tools/build-sdk.ps1 (ele roda o ApiDump).")
    db = json.loads(db_path.read_text(encoding="utf-8-sig"))

    # a mesma typelib pode vir do .tlb e de um .dll que a embute: junta pelo nome, sem repetir tipo
    merged = {}
    for l in db.get("typelibs", []):
        if not l.get("types"):
            continue
        if l["name"] not in merged:
            merged[l["name"]] = dict(l, types=list(l["types"]))
            continue
        m = merged[l["name"]]
        have = {t["name"] for t in m["types"]}
        m["types"] += [t for t in l["types"] if t["name"] not in have]
        m["fileName"] += " + " + l["fileName"]
    libs = list(merged.values())
    members_of = defaultdict(set)
    for l in libs:
        for t in l["types"]:
            members_of[t["name"]] |= {m["name"] for m in (t.get("members") or []) + (t.get("vars") or [])}
    notes = collect_notes(members_of)

    # quem implementa / herda de quem (para navegar de _IFooAuto para Foo e vice-versa)
    implemented_by = defaultdict(set)
    for l in libs:
        for t in l["types"]:
            for i in t.get("implements") or []:
                implemented_by[i["name"]].add(t["name"])
    where = {}
    for l in libs:
        for t in l["types"]:
            where.setdefault(t["name"], l["name"])

    # limpa o conteudo, nao a pasta (pode estar aberta num terminal ou no explorador)
    out.mkdir(parents=True, exist_ok=True)
    for child in out.iterdir():
        if child.is_dir():
            shutil.rmtree(child)
        else:
            child.unlink()

    def link_type(name, from_lib):
        lib = where.get(name)
        if not lib:
            return f"`{name}`"
        rel = f"{safe(name)}.md" if lib == from_lib else f"../{safe(lib)}/{safe(name)}.md"
        return f"[`{name}`]({rel})"

    stats = {"types": 0, "members": 0, "member_doc": 0, "values": 0, "value_doc": 0, "noted": 0}
    lib_rows = []
    for l in sorted(libs, key=lambda x: x["name"]):
        lname = l["name"]
        ldir = out / safe(lname)
        ldir.mkdir()
        by_kind = defaultdict(list)
        for t in sorted(l["types"], key=lambda x: x["name"].lower()):
            stats["types"] += 1
            by_kind[t["kind"]].append(t)
            lines = [f"# {t['name']}", "",
                     f"**{KIND_PT.get(t['kind'], t['kind'])}** da typelib `{lname}` (`{l['fileName']}`)"
                     + (f" · GUID `{t['guid']}`" if t.get("guid") else ""), ""]
            if t.get("doc"):
                lines += [f"> {md(t['doc'])}", ""]
            impl = [i["name"] for i in t.get("implements") or [] if i["name"] not in ("IDispatch", "IUnknown")]
            if impl:
                lines.append("Implementa / herda: " + ", ".join(link_type(i, lname) for i in impl))
            if implemented_by.get(t["name"]):
                lines.append("Implementado por: " + ", ".join(link_type(i, lname) for i in sorted(implemented_by[t["name"]])))
            if t["kind"] in ("dispinterface", "coclass", "enum", "interface") and not t["name"].startswith("_"):
                lines.append(f"SDK oficial (2023, online): [{lname}~{t['name']}]({SIEMENS}{lname}~{t['name']}.html)")
            lines.append("")

            vars_ = t.get("vars") or []
            if vars_:
                lines += ["## Valores", "", "| constante | valor | hex | descricao |", "|---|---:|---|---|"]
                for v in vars_:
                    stats["values"] += 1
                    stats["value_doc"] += bool(v.get("doc"))
                    val = v.get("value")
                    hx = f"0x{val & 0xFFFFFFFF:08X}" if isinstance(val, int) else ""
                    lines.append(f"| `{v['name']}` | {val if val is not None else ''} | {hx} | {md(v.get('doc'))} |")
                lines.append("")

            members = merge_members(t.get("members") or [])
            if members:
                lines += ["## Membros", "", "| membro | tipo | descricao |", "|---|---|---|"]
                for e in members:
                    flag = " 📝" if notes.get((t["name"], e["name"])) else ""
                    lines.append(f"| [`{e['name']}`](#{e['name'].lower()}){flag} | {e['label']} | {md(e['doc'])} |")
                lines += ["", "📝 = tem nota medida no projeto.", ""]
                for e in members:
                    stats["members"] += 1
                    stats["member_doc"] += bool(e["doc"])
                    lines += [f"### {e['name']}", "", f"*{e['label']}*", ""]
                    if e["doc"]:
                        lines += [f"> {md(e['doc'])}", ""]
                    for v in e["variants"]:
                        kind = v.get("kind")
                        lines.append(f"- `{kind}` `{signature(t, v)}` · dispid {v.get('dispId')}"
                                     + (f" · {', '.join(v['flags'])}" if v.get("flags") else ""))
                    lines.append("")
                    ns = notes.get((t["name"], e["name"]))
                    if ns:
                        stats["noted"] += 1
                        lines += ["**Notas medidas (o que o SDK nao conta):**", ""]
                        for (f, link), n, sec, snip in ns[:12]:
                            lines.append(f"- [{f}:{n}]({link}) — *{md(sec)}* — {md(snip)}")
                        if len(ns) > 12:
                            lines.append(f"- … e mais {len(ns) - 12} citacoes")
                        lines.append("")
                    if not t["name"].startswith("_"):
                        lines += [f"SDK oficial: [{lname}~{t['name']}~{e['name']}]"
                                  f"({SIEMENS}{lname}~{t['name']}~{e['name']}.html)", ""]
            (ldir / f"{safe(t['name'])}.md").write_text("\n".join(lines), encoding="utf-8")

        idx = [f"# {lname}", "", f"`{l['fileName']}`" + (f" — {md(l.get('doc'))}" if l.get("doc") else ""), ""]
        for kind in ("dispinterface", "coclass", "interface", "enum", "record", "module", "alias", "union"):
            ts = by_kind.get(kind)
            if not ts:
                continue
            idx += [f"## {KIND_PT.get(kind, kind)} ({len(ts)})", "", "| nome | descricao |", "|---|---|"]
            idx += [f"| [`{t['name']}`]({safe(t['name'])}.md) | {md(t.get('doc'))} |" for t in ts]
            idx.append("")
        (ldir / "README.md").write_text("\n".join(idx), encoding="utf-8")
        lib_rows.append((lname, l["fileName"], len(l["types"]), l.get("doc")))

    host = db.get("host") or {}
    readme = [
        "# SDK local do Solid Edge (gerado)",
        "",
        "Gerado por `tools/build_sdk.py` a partir das type libraries **desta** instalacao"
        + (f" ({md(json.dumps(host, ensure_ascii=False))})" if host else "") + f", em {db.get('generatedAtUtc', '?')}.",
        "**Nao versionado** (o texto das descricoes e da Siemens e o repositorio e publico).",
        "Para refazer: `powershell -ExecutionPolicy Bypass -File tools\\build-sdk.ps1`.",
        "",
        "Como ler:",
        "- **Descricao** de tipos, membros e constantes: helpstring oficial embutido no typelib.",
        "- **Assinatura** com direcao de cada parametro (`[in]`, `[out]`, `[in,out]`, `opt`, `retval`) e DISPID —"
        " o que o SDK online nao mostra e o que decide os erros de marshaling.",
        "- **Notas medidas** (📝): onde a skill `solid-edge-com` registrou o comportamento real. Prevalecem sobre a descricao.",
        "- **SDK oficial**: link da pagina do membro (SDK 2023 online) para Remarks, parametros e exemplos;"
        " membros novos do 2026 podem nao ter pagina.",
        "- Unidades: o SDK diz metro e radiano para tudo; a skill registra as excecoes medidas (ex.: `HoleData.BottomAngle` em graus).",
        "- Busca rapida no terminal: `python tools/apiq.py doc HoleData.BottomAngle`.",
        "",
        f"Totais: {stats['types']} tipos · {stats['members']} membros ({stats['member_doc']} com descricao oficial) · "
        f"{stats['values']} constantes ({stats['value_doc']} com descricao) · {stats['noted']} membros com nota medida.",
        "",
        "| typelib | arquivo | tipos | descricao |",
        "|---|---|---:|---|",
    ]
    readme += [f"| [{n}]({safe(n)}/README.md) | `{f}` | {c} | {md(d)} |" for n, f, c, d in lib_rows]
    readme += ["", "Comece por: [Application](SolidEdgeFramework/Application.md) · "
               "[PartDocument](SolidEdgePart/PartDocument.md) · [Models](SolidEdgePart/Models.md) · "
               "[Face](SolidEdgeGeometry/Face.md) · [Occurrence](SolidEdgeAssembly/Occurrence.md) · "
               "[DraftDocument](SolidEdgeDraft/DraftDocument.md) · [constantes](SolidEdgeConstants/README.md)", ""]
    (out / "README.md").write_text("\n".join(readme), encoding="utf-8")
    print(f"build_sdk: {out} - " + ", ".join(f"{k}={v}" for k, v in stats.items()))


if __name__ == "__main__":
    main()

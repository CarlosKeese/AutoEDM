#!/usr/bin/env python3
"""Atalho do AutoEDM para o apiq.py da skill solid-edge-com (que mora no repo solid-edge-skills).

    python tools/apiq.py sig "Face.GetRange"        # repassa tudo ao apiq.py da skill
    python tools/apiq.py --skill-dir                # so imprime onde a skill foi achada

Ordem de busca da skill:
  1. SOLID_EDGE_COM_SKILL (pasta que tem o SKILL.md)
  2. clone vizinho: ../solid-edge-skills/plugins/solid-edge-com/skills/solid-edge-com
  3. plugin instalado: ~/.claude/plugins/cache/**/skills/solid-edge-com (o mais recente)
  4. espelho antigo: ~/.claude/skills/solid-edge-com
As notas medidas do AutoEDM (docs/MEMORIA_SOLID_EDGE_COM.md, docs/sdk/) entram pelo APIQ_PROJECT.
So biblioteca padrao.
"""
import os
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SKILL_IN_REPO = Path("plugins") / "solid-edge-com" / "skills" / "solid-edge-com"


def skill_dir():
    """Pasta da skill solid-edge-com, ou None."""
    candidates = []
    env = os.environ.get("SOLID_EDGE_COM_SKILL")
    if env:
        candidates.append(Path(env))
    candidates.append(ROOT.parent / "solid-edge-skills" / SKILL_IN_REPO)
    cache = Path.home() / ".claude" / "plugins" / "cache"
    if cache.is_dir():
        found = [p.parent for p in cache.rglob("skills/solid-edge-com/SKILL.md")]
        candidates.extend(sorted(found, key=lambda p: p.stat().st_mtime, reverse=True))
    candidates.append(Path.home() / ".claude" / "skills" / "solid-edge-com")
    for c in candidates:
        if (c / "SKILL.md").is_file() and (c / "scripts" / "apiq.py").is_file():
            return c.resolve()
    return None


def main(argv):
    skill = skill_dir()
    if skill is None:
        print("apiq: skill solid-edge-com nao encontrada. Instale o plugin "
              "(/plugin marketplace add CarlosKeese/solid-edge-skills) ou clone o repo ao lado do AutoEDM.",
              file=sys.stderr)
        return 2
    if argv[:1] == ["--skill-dir"]:
        print(skill)
        return 0
    env = dict(os.environ)
    env.setdefault("APIQ_PROJECT", str(ROOT))
    return subprocess.call([sys.executable, str(skill / "scripts" / "apiq.py"), *argv], env=env)


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))

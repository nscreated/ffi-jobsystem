#!/usr/bin/env bash
# Builds a single-file Linux executable: tools/extractor/dist/ff1-extract
set -euo pipefail
cd "$(dirname "$0")"
python3 -m venv .venv
.venv/bin/pip install -q --upgrade pip
.venv/bin/pip install -q UnityPy pillow pyinstaller

# Collect every package UnityPy's texture/audio paths load native code or data from.
ARGS=()
for pkg in UnityPy fmod_toolkit pyfmodex astc_encoder archspec texture2ddecoder etcpak; do
  if .venv/bin/python -c "import importlib.util,sys; sys.exit(0 if importlib.util.find_spec('$pkg') else 1)"; then
    ARGS+=(--collect-all "$pkg")
  fi
done

# tools/monsters (gen.py, data.py) is imported at run time for the monsters step
.venv/bin/pyinstaller --onefile --clean --name ff1-extract --paths ../monsters --hidden-import gen --hidden-import data "${ARGS[@]}" ff1_extract.py
echo
echo "Built: $(pwd)/dist/ff1-extract"

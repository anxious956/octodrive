"""Builds notebooks/train_driver.ipynb from train/train_driver.py.

The training code lives in one place, the .py file. Lines starting with `# %%` split it
into notebook cells, and `# %% [markdown]` starts a text cell. Run this after editing it:

    python tools/make_notebook.py
"""

import json
from pathlib import Path

root = Path(__file__).resolve().parent.parent
source = (root / "train" / "train_driver.py").read_text(encoding="utf-8").splitlines()

cells = []
kind, lines = None, []


def close():
    if kind is None:
        return
    while lines and not lines[-1].strip():
        lines.pop()
    if kind == "markdown":
        text = [line[2:] if line.startswith("# ") else line.lstrip("#") for line in lines]
        cells.append({"cell_type": "markdown", "metadata": {}, "source": "\n".join(text)})
    else:
        cells.append({"cell_type": "code", "metadata": {}, "execution_count": None, "outputs": [], "source": "\n".join(lines)})


for line in source:
    if line.startswith("# %%"):
        close()
        kind = "markdown" if "[markdown]" in line else "code"
        lines = []
    elif kind is not None:
        lines.append(line)
close()

notebook = {
    "cells": cells,
    "metadata": {
        # Colab starts the GPU type named here when the notebook opens. Without one it picks its
        # own default (often T4), so ask for an A100; change it under Runtime > Change runtime type.
        "accelerator": "GPU",
        "colab": {"provenance": [], "gpuType": "A100", "machine_shape": "hm"},
        "kernelspec": {"display_name": "Python 3", "name": "python3"},
        "language_info": {"name": "python"},
    },
    "nbformat": 4,
    "nbformat_minor": 5,
}
out = root / "notebooks" / "train_driver.ipynb"
out.parent.mkdir(exist_ok=True)
out.write_text(json.dumps(notebook, indent=1), encoding="utf-8")
print(f"Wrote {out} with {len(cells)} cells")

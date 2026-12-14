"""Builds the Colab notebooks from train/train_driver.py.

The training code lives in one place, the .py file. Lines starting with `# %%` split it
into notebook cells, and `# %% [markdown]` starts a text cell. Run this after editing it:

    python tools/make_notebook.py

It writes two notebooks that differ only in the model size:
    notebooks/train_driver.ipynb        the original model ("big")
    notebooks/train_driver_small.ipynb  the smaller model ("small")
"""

import json
from pathlib import Path

root = Path(__file__).resolve().parent.parent
script = (root / "train" / "train_driver.py").read_text(encoding="utf-8")
BIG = 'MODEL_SIZE = os.environ.get("OCTODRIVE_MODEL", "big")'
assert BIG in script, "MODEL_SIZE line not found in train_driver.py"


def cells_of(source):
    cells = []
    kind, lines = None, []

    def close():
        while lines and not lines[-1].strip():
            lines.pop()
        if kind == "markdown":
            text = [line[2:] if line.startswith("# ") else line.lstrip("#") for line in lines]
            cells.append({"cell_type": "markdown", "metadata": {}, "source": "\n".join(text)})
        elif kind == "code":
            cells.append({"cell_type": "code", "metadata": {}, "execution_count": None, "outputs": [], "source": "\n".join(lines)})

    for line in source.splitlines():
        if line.startswith("# %%"):
            close()
            kind = "markdown" if "[markdown]" in line else "code"
            lines = []
        elif kind is not None:
            lines.append(line)
    close()
    return cells


def write(source, name):
    notebook = {
        "cells": cells_of(source),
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
    out = root / "notebooks" / name
    out.parent.mkdir(exist_ok=True)
    out.write_text(json.dumps(notebook, indent=1), encoding="utf-8")
    print(f"Wrote {out} with {len(notebook['cells'])} cells")


write(script, "train_driver.ipynb")
write(script.replace(BIG, BIG.replace('"big"', '"small"')), "train_driver_small.ipynb")

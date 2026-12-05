#!/usr/bin/env python3
"""Puts the prototype directions into the details for a screenshot run (`in`), and takes them out again (`out`).

Run from the repository root. Never commit the view while the directions are in it."""
import sys
from pathlib import Path

VIEW = Path("src/Mindweave.Desktop/Views/Pages/SummaryNetworkHomeView.axaml")
FRAGMENT = Path(__file__).with_name("variants.axaml.fragment")
ANCHOR = "        <!-- A recommended node (§10.3.2)"
START = "        <!-- PROTOTYPE (prototypes/details-panel)"

text = VIEW.read_text(encoding="utf-8")
if START in text:
    head, rest = text.split(START, 1)
    text = head + rest[rest.index(ANCHOR):]
if sys.argv[1:] == ["in"]:
    text = text.replace(ANCHOR, FRAGMENT.read_text(encoding="utf-8") + "\n" + ANCHOR, 1)
VIEW.write_text(text, encoding="utf-8")

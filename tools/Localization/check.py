"""Cross-check shipped outputs without restoring the generator or executing a submodule."""
import csv
from pathlib import Path
import re
import string
import xml.etree.ElementTree as ET

here = Path(__file__).resolve().parent
product = here.parents[1] / "ToolProbe"
assets = product / "Localization"
with (here / "Texts.csv").open(encoding="utf-8-sig", newline="") as source:
    header, *rows = csv.reader(source, strict=True)

if header != "Key,Parameter,ja-jp,en-us,zh-cn,zh-tw,ko-kr,es-es,ar-sa,id-id".split(","):
    raise ValueError("Unexpected localization column order")
keys = set()
for row in rows:
    key = row[0]
    if len(row) != len(header) or not re.fullmatch("[A-Z][A-Za-z0-9]+", key) or key in keys:
        raise ValueError(f"Invalid row or duplicate key: {key}")
    keys.add(key)
    if not all(value.strip() for value in row[2:4]) or any(row[4:]):
        raise ValueError(f"Blank translation or language not enabled for shipping: {key}")
    fields = [sorted(f for _, f, _, _ in string.Formatter().parse(v) if f is not None)
              for v in row[2:4]]
    if fields[0] != fields[1] or any(not f.isdecimal() for f in fields[0]):
        raise ValueError(f"Placeholder mismatch: {key}")

for column, suffix in [(2, ""), (3, ".en")]:
    resources = ET.parse(assets / f"Texts{suffix}.resx").findall("data")
    translations = {node.attrib["name"]: node.findtext("value") for node in resources}
    expected = {row[0]: row[column] for row in rows}
    expected["CurrentCulture"] = header[column]
    if len(resources) != len(expected) or translations != expected:
        raise ValueError(f"Regenerate resources for {header[column]}")

generated = (assets / "Texts.g.cs").read_text(encoding="utf-8-sig")
properties = re.findall(r'public static string (\w+) => GetString\("(\w+)"\);', generated)
if sorted(properties) != sorted((k, k) for k in keys | {"CurrentCulture"}):
    raise ValueError("Unexpected generated properties")
used = set()
for path in [*product.glob("VideoPdf*.cs"), product / "PdfOutputPolicy.cs", assets / "Messages.cs"]:
    text = path.read_text(encoding="utf-8-sig")
    if re.search(r"[\u3040-\u30ff\u4e00-\u9fff]", text):
        raise ValueError(f"Move UI text in {path.name} to Texts.csv")
    used.update(re.findall(r"\bTexts\.(\w+)", text))
if used - {"Culture"} != keys:
    raise ValueError(f"Unreferenced or missing translation: {keys ^ (used - {'Culture'})}")
print(f"PASS {len(keys)} localization keys x 2, generated resources, references and placeholders")

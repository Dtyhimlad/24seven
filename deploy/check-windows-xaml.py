"""Guard against translating WPF control identifiers instead of visible UI text."""
import pathlib
import re
import xml.etree.ElementTree as ET

root = pathlib.Path("windows/24seven.Windows")
ns = "{http://schemas.microsoft.com/winfx/2006/xaml}"
main = root / "MainWindow.xaml"
code = "\n".join(p.read_text(encoding="utf-8-sig") for p in root.glob("MainWindow*.cs"))
for path in root.glob("*.xaml"):
    doc = ET.parse(path)
    for node in doc.iter():
        name = node.attrib.get(ns + "Name")
        if name is not None and not re.fullmatch(r"[A-Za-z_][A-Za-z0-9_]*", name):
            raise SystemExit(f"{path}: invalid x:Name {name!r}")
        if path == main:
            for event in ("Click", "Checked", "Unchecked", "SelectionChanged", "SelectedDateChanged"):
                handler = node.attrib.get(event)
                if handler and not re.search(r"\b" + re.escape(handler) + r"\s*\(", code):
                    raise SystemExit(f"{path}: missing handler {handler}")
    if path == main:
        assert any(n.attrib.get(ns + "Name") == "Password" and n.tag.endswith("}PasswordBox") for n in doc.iter()), "PasswordBox identifier must remain Password"
print("Windows XAML identifiers and main-window event handlers validated.")

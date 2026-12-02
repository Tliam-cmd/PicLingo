"""[Pending macOS verification] Generate sample Excel workbooks matching the test PSDs without overwriting existing files."""
import argparse
from pathlib import Path

from openpyxl import Workbook


def main():
    parser = argparse.ArgumentParser(description="Generate sample PSD translation workbooks")
    parser.add_argument("--out-dir", type=Path, default=Path(__file__).parent / "test-samples")
    args = parser.parse_args()
    folder = args.out_dir.resolve()
    folder.mkdir(parents=True, exist_ok=True)
    content = [
        ["headline", "Summer Sale", "Summer Sale (DE)", "Summer Sale (FR)", "Summer Sale (JA)"],
        ["discount", "Save up to 50%", "Save up to 50% (DE)", "Save up to 50% (FR)", "Save up to 50% (JA)"],
        ["button", "Shop Now", "Shop Now (DE)", "Shop Now (FR)", "Shop Now (JA)"]
    ]
    variants = {
        "translation-template.xlsx": (["Key", "en", "de", "fr", "ja"], content),
        "english-first-col-variant.xlsx": (["English", "DE", "French", "Japanese"], [row[1:] for row in content]),
        "alt-headers-variant.xlsx": (["English source", "German", "French", "JA"], [row[1:] for row in content])
    }
    for name, (headers, rows) in variants.items():
        path = folder / name
        if path.exists():
            raise FileExistsError("File already exists; refusing to overwrite: " + str(path))
        book = Workbook()
        sheet = book.active
        sheet.title = "Translations"
        sheet.append(headers)
        for row in rows:
            sheet.append(row)
        sheet.freeze_panes = "A2"
        for column in sheet.columns:
            sheet.column_dimensions[column[0].column_letter].width = 32
        book.save(path)
        book.close()
        print(path)


if __name__ == "__main__":
    main()

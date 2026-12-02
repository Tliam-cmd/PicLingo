"""[Pending macOS hardware verification] Excel header recognition and entry matching; shared logic testable independently."""
import re


def header_token(value):
    return str(value or "").strip().casefold().replace("_", "-")


def language_code(value, config):
    token = header_token(value)
    for code, aliases in config["language_aliases"].items():
        if token in {header_token(item) for item in [code] + aliases}:
            return code
    # Unlisted columns only match explicit BCP-47 language codes so note columns are not mistaken for languages.
    if re.fullmatch(r"[a-z]{2}(?:-[a-z]{2})?", token):
        parts = token.split("-")
        return parts[0] + ("-" + parts[1].upper() if len(parts) == 2 else "")
    return None


def normalize_text(value, config):
    value = str(value)
    options = config["text_normalization"]
    if options["normalize_newlines"]:
        value = value.replace("\r\n", "\n").replace("\r", "\n")
    if options["trim"]:
        value = value.strip()
    return value if options["case_sensitive"] else value.lower()


def read_excel(path, requested_language, config, log):
    from openpyxl import load_workbook

    target = language_code(requested_language, config)
    if not target:
        raise ValueError("Unrecognized target language; please configure it in language_aliases")
    if target.split("-")[0] in ("ar", "he", "fa", "ur") and not config.get("rtl_enabled"):
        raise ValueError("Please enable experimental RTL first; Arabic/Hebrew layout requires client proof sign-off")
    book = load_workbook(path, read_only=True, data_only=False)
    try:
        sheet_name = config["worksheet"]
        if sheet_name is None and len(book.sheetnames) != 1:
            raise ValueError("Excel workbook contains multiple sheets; please specify one in worksheet")
        sheet = book[sheet_name] if sheet_name else book[book.sheetnames[0]]
        rows = sheet.iter_rows(min_row=config["header_row"])
        header_cells = next(rows, None)
        if not header_cells:
            raise ValueError("Excel sheet has no header row")
        headers = [cell.value for cell in header_cells]
        languages = {}
        key_column = None
        source_column = None
        key_headers = {header_token(item) for item in config["key_headers"]}
        source_headers = {header_token(item) for item in config["source_headers"]}
        for index, header in enumerate(headers):
            token = header_token(header)
            if token in key_headers:
                if key_column is not None:
                    raise ValueError("Multiple Key columns found; please remove ambiguous columns")
                key_column = index
            elif token in source_headers:
                if source_column is not None:
                    raise ValueError("Multiple source text columns found")
                source_column = index
            else:
                code = language_code(header, config)
                if code:
                    if code in languages:
                        raise ValueError("Multiple headers map to the same language: " + code)
                    languages[code] = index
        english_column = languages.get(config["source_language"])
        if source_column is not None and english_column is not None:
            raise ValueError("Both a source column and a source language column exist; please keep only one in the template")
        source_column = source_column if source_column is not None else english_column
        # When neither a Key nor a known source header is present, treat the first column as source text and log this inference.
        if source_column is None and key_column is None:
            if 0 in languages.values():
                raise ValueError("First column is recognized as a target language; cannot infer English source column")
            source_column = 0
            log("warning", "Excel Recognition", "Unknown first column header; treating as English source", header=headers[0])
        if target not in languages:
            raise ValueError("Target language column not found in Excel: " + target)
        match_column = key_column if config["match_by"] == "key" else source_column
        if config["match_by"] == "manual":
            match_column = key_column if key_column is not None else source_column
        if match_column is None:
            raise ValueError("Missing required column for selected match mode; check match_by and headers")
        log("info", "Excel Recognition", "Header recognition completed", worksheet=sheet.title,
            headers=headers, language_columns={code: index + 1 for code, index in languages.items()},
            source_column=None if source_column is None else source_column + 1,
            key_column=None if key_column is None else key_column + 1, target=target,
            match_by=config["match_by"], target_name=config["language_names"].get(target, target))
        entries = []
        seen_columns = {}
        for number, cells in enumerate(rows, config["header_row"] + 1):
            values = [cell.value for cell in cells]
            if all(value is None or value == "" for value in values):
                continue
            for cell in cells:
                if cell.data_type in ("f", "e"):
                    raise ValueError("Row %s contains a formula or error cell; please paste as plain values before importing" % number)
            source = values[match_column]
            if source is None or not str(source).strip():
                log("warning", "Excel Read", "Match column is empty; skipping row", row=number)
                continue
            key = normalize_text(source, config)
            duplicate_fields = []
            for label, column in (("Key", key_column), ("Source", source_column)):
                if column is None or values[column] is None or not str(values[column]).strip():
                    continue
                normalized = normalize_text(values[column], config)
                seen = seen_columns.setdefault(label, set())
                if normalized in seen:
                    duplicate_fields.append(label)
            if duplicate_fields:
                if config["duplicates"] == "error":
                    raise ValueError("Duplicate entry at row %s: %s" % (number, key))
                log("warning", "Excel Read", "Duplicate entry; using the first occurrence", row=number, key=key, fields=duplicate_fields)
                continue
            for label, column in (("Key", key_column), ("Source", source_column)):
                if column is not None and values[column] is not None and str(values[column]).strip():
                    seen_columns.setdefault(label, set()).add(normalize_text(values[column], config))
            translation = values[languages[target]]
            if translation is None or not str(translation).strip():
                if config["empty_translation"] == "error":
                    raise ValueError("Empty translation at row %s" % number)
                translation = None
                log("warning", "Excel Read", "Empty translation; keeping source text", row=number, key=key)
            entries.append({"row": number, "match": key,
                            "key": None if key_column is None else str(values[key_column] or ""),
                            "source": None if source_column is None else str(values[source_column] or ""),
                            "translation": None if translation is None else str(translation)})
        if not entries:
            raise ValueError("No usable entries found in Excel")
        return target, entries
    finally:
        book.close()

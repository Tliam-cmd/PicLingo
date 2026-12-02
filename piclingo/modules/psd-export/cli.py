"""[Pending macOS hardware verification] PSD Phase 1 CLI entry point; writes all state into an isolated run directory."""
import argparse
import contextlib
import hashlib
import json
import os
import platform
import shutil
import struct
import subprocess
import sys
import time
import traceback
import uuid
import zlib
from pathlib import Path

from excel_map import header_token, read_excel

RESOURCE_ROOT = Path(getattr(sys, "_MEIPASS", Path(__file__).resolve().parent))
ROOT = Path(os.environ.get("PICLINGO_PSD_HOME", str(RESOURCE_ROOT)))


def json_write(path, value):
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2), encoding="utf-8")


def file_hash(path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


class Journal:
    def __init__(self, path):
        self.path = path
        self.step = "init"

    def __call__(self, level, step, message, **details):
        event = {"time": time.strftime("%Y-%m-%dT%H:%M:%S%z"), "level": level,
                 "step": step, "message": message, "details": details}
        with self.path.open("a", encoding="utf-8") as stream:
            stream.write(json.dumps(event, ensure_ascii=False) + "\n")
        print(json.dumps(event, ensure_ascii=False), flush=True)

    @contextlib.contextmanager
    def timing(self, name):
        self.step = name
        started = time.monotonic()
        self("info", name, "started")
        try:
            yield
        except BaseException:
            self("error", name, "step failed", elapsed_ms=round((time.monotonic() - started) * 1000))
            raise
        else:
            self("info", name, "completed", elapsed_ms=round((time.monotonic() - started) * 1000))


def load_config(path):
    config = json.loads(path.read_text(encoding="utf-8-sig"))
    allowed = {
        "match_by": ("source", "key", "manual"), "hidden_layers": ("skip", "include"),
        "duplicates": ("first_warn", "error"), "empty_translation": ("keep_warn", "error"),
        "unmatched": ("keep_report", "error"), "missing_font": ("skip_report", "error")
    }
    for key, choices in allowed.items():
        if config[key] not in choices:
            raise ValueError("Config %s must be one of %s" % (key, choices))
    output = config["output"]
    if output["format"] not in ("png", "jpg", "psd") or output["size"] != "original":
        raise ValueError("Output only supports original-size PNG / JPG / PSD")
    if output["overwrite"]:
        raise ValueError("Phase 1 prohibits overwriting outputs; please choose a different output filename")
    if config["overflow"]["strategy"] not in ("warn", "shrink"):
        raise ValueError("Overflow strategy must be 'warn' or 'shrink'")
    if not 1 <= float(config["overflow"]["minimum_font_size"]) <= 1000:
        raise ValueError("minimum_font_size must be between 1 and 1000")
    if not 0 <= int(output["jpg_quality"]) <= 100:
        raise ValueError("jpg_quality must be between 0 and 100")
    smart = config["smart_objects"]
    if smart["embedded"] not in ("process", "skip") or smart["linked"] != "report":
        raise ValueError("smart_objects config only supports embedded=process/skip and linked=report")
    if not isinstance(smart["max_depth"], int) or not 0 <= smart["max_depth"] <= 20:
        raise ValueError("smart_objects.max_depth must be between 0 and 20")
    ps = config["photoshop"]
    for key in ("retry_delay_seconds", "probe_timeout_seconds", "task_timeout_seconds", "expected_major"):
        if not isinstance(ps[key], int) or ps[key] <= 0:
            raise ValueError("photoshop.%s must be a positive integer" % key)
    if not isinstance(ps["busy_retries"], int) or not 0 <= ps["busy_retries"] <= 10:
        raise ValueError("busy_retries must be between 0 and 10")
    if ps["task_timeout_seconds"] < 5:
        raise ValueError("task_timeout_seconds must be at least 5 seconds")
    if not config["photoshop"]["suppress_dialogs"]:
        raise ValueError("Automation requires suppress_dialogs=true to prevent modal dialogs from blocking unattended runs")
    if config["header_row"] < 1:
        raise ValueError("header_row must be >= 1")
    aliases_seen = {}
    for code, aliases in config["language_aliases"].items():
        for alias in [code] + aliases:
            token = header_token(alias)
            if not token:
                raise ValueError("Language alias cannot be empty")
            if token in aliases_seen and aliases_seen[token] != code:
                raise ValueError("Duplicate language alias mapping: " + str(alias))
            aliases_seen[token] = code
    return config


@contextlib.contextmanager
def photoshop_lock():
    # OS lock is released on process exit; keep the lock file on disk to avoid a concurrency race window.
    lock_path = ROOT / "runs" / "photoshop.lock"
    lock_path.parent.mkdir(parents=True, exist_ok=True)
    with lock_path.open("a+b") as stream:
        stream.seek(0, os.SEEK_END)
        if stream.tell() == 0:
            stream.write(b"0")
            stream.flush()
        stream.seek(0)
        try:
            if os.name == "nt":
                import msvcrt
                msvcrt.locking(stream.fileno(), msvcrt.LK_NBLCK, 1)
            else:
                import fcntl
                fcntl.flock(stream.fileno(), fcntl.LOCK_EX | fcntl.LOCK_NB)
        except OSError as error:
            raise RuntimeError("Another PSD task is currently using Photoshop; please wait for it to finish") from error
        try:
            marker = ROOT / "runs" / "RECOVERY_REQUIRED.json"
            if marker.exists():
                raise RuntimeError("A previous invocation timed out with an uncertain execution state. Inspect " + str(marker) + " and follow the README recovery steps before retrying")
            yield
        finally:
            stream.seek(0)
            if os.name == "nt":
                msvcrt.locking(stream.fileno(), msvcrt.LK_UNLCK, 1)
            else:
                fcntl.flock(stream.fileno(), fcntl.LOCK_UN)


def bridge_command(config, driver, transport, probe=False):
    ps = config["photoshop"]
    if sys.platform == "win32":
        powershell = shutil.which("powershell.exe")
        if not powershell:
            raise RuntimeError("Windows PowerShell not found")
        command = [powershell, "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-STA",
                   "-File", str(RESOURCE_ROOT / "adapters" / "windows.ps1"), "-Driver", str(driver),
                   "-TransportLog", str(transport), "-ProgId", ps["windows_progid"],
                   "-Retries", str(ps["busy_retries"]), "-DelaySeconds", str(ps["retry_delay_seconds"])]
        if probe:
            command.append("-Probe")
        return command
    if sys.platform == "darwin":
        app = Path(ps["mac_application"]).expanduser()
        if not app.is_dir():
            raise FileNotFoundError("Photoshop application not found; update photoshop.mac_application: " + str(app))
        code = ('"PICLINGO_PROBE:" + app.version + ":documents=" + app.documents.length;'
                if probe else "$.evalFile(File(" + json.dumps(str(driver), ensure_ascii=True) + "));" )
        timeout = ps["probe_timeout_seconds"] if probe else ps["task_timeout_seconds"]
        return ["/usr/bin/osascript", str(RESOURCE_ROOT / "adapters" / "macos.applescript"), str(app), code,
                str(timeout), str(ps["busy_retries"]), str(ps["retry_delay_seconds"])]
    raise RuntimeError("Only Windows and macOS are currently supported")


def invoke_bridge(config, driver, run_dir, log, probe=False):
    transport = run_dir / ("probe-transport.jsonl" if probe else "transport.jsonl")
    command = bridge_command(config, driver, transport, probe)
    timeout = config["photoshop"]["probe_timeout_seconds" if probe else "task_timeout_seconds"]
    offsets = {}
    paths = [transport] if probe else [transport, run_dir / "photoshop.jsonl"]

    def pump():
        for path in paths:
            if not path.exists():
                continue
            with path.open("rb") as stream:
                stream.seek(offsets.get(path, 0))
                chunk = stream.read()
            end = chunk.rfind(b"\n") + 1
            if end:
                for line in chunk[:end].decode("utf-8-sig").splitlines():
                    if not line.strip():
                        continue
                    event = json.loads(line)
                    log(event.get("level", "info"), event.get("step", "Photoshop"),
                        event.get("message", ""), source_details=event.get("details", {}))
                offsets[path] = offsets.get(path, 0) + end

    stdout_path = run_dir / ("probe-output.txt" if probe else "bridge-output.txt")
    with stdout_path.open("wb") as output:
        process = subprocess.Popen(command, stdout=output, stderr=subprocess.STDOUT)
        started = time.monotonic()
        try:
            while process.poll() is None:
                pump()
                if time.monotonic() - started > timeout:
                    raise TimeoutError("Invocation exceeded %s seconds; Photoshop may be showing a dialog, busy, or still executing" % timeout)
                time.sleep(0.2)
        except BaseException:
            # Only terminate the bridge child process; never force-quit the user's Photoshop instance.
            if process.poll() is None:
                process.kill()
            process.wait()
            json_write(ROOT / "runs" / "RECOVERY_REQUIRED.json", {
                "run_dir": str(run_dir), "probe": probe,
                "message": "Invocation interrupted. Check whether Photoshop is still busy or has unfinished scripts/documents, then follow the README recovery steps."})
            raise
        finally:
            pump()
    raw_output = stdout_path.read_text(encoding="utf-8-sig", errors="replace")
    if raw_output.strip():
        log("info" if process.returncode == 0 else "error", "Bridge Output", raw_output.strip())
    if process.returncode:
        raise RuntimeError("Photoshop bridge failed with exit code %s; see full output at %s" % (process.returncode, stdout_path))
    return raw_output


def make_driver(request, run_dir):
    driver = run_dir / "driver.jsx"
    # ASCII JSON literals are ES3-compatible and prevent paths or translations from being evaluated as script code.
    source = "// [Pending macOS hardware verification] Generated by CLI.\n"
    source += "var PL_REQUEST = " + json.dumps(request, ensure_ascii=True) + ";\n"
    source += "$.evalFile(File(" + json.dumps(str(RESOURCE_ROOT / "photoshop" / "shared.jsx"), ensure_ascii=True) + "));\n"
    driver.write_text(source, encoding="utf-8")
    return driver


def inspect_png(path):
    with path.open("rb") as stream:
        data = stream.read(24)
    if len(data) != 24 or data[:8] != b"\x89PNG\r\n\x1a\n" or data[12:16] != b"IHDR":
        raise ValueError("Output is not a valid PNG file")
    dimensions = struct.unpack(">II", data[16:24])
    if not all(dimensions):
        raise ValueError("Invalid PNG dimensions")
    with path.open("rb") as stream:
        stream.seek(8)
        image_data = False
        while True:
            header = stream.read(8)
            if len(header) != 8:
                raise ValueError("PNG is missing IEND chunk")
            length, kind = struct.unpack(">I4s", header)
            # Stream checksum verification to avoid loading a large single chunk into memory at once.
            checksum = zlib.crc32(kind)
            remaining = length
            while remaining:
                block = stream.read(min(remaining, 1024 * 1024))
                if not block:
                    raise ValueError("Incomplete PNG data")
                checksum = zlib.crc32(block, checksum)
                remaining -= len(block)
            expected = stream.read(4)
            if len(expected) != 4 or checksum & 0xFFFFFFFF != struct.unpack(">I", expected)[0]:
                raise ValueError("PNG CRC verification failed")
            image_data = image_data or kind == b"IDAT"
            if kind == b"IEND":
                if not image_data or length or stream.read(1):
                    raise ValueError("Malformed PNG IEND chunk")
                break
    return dimensions


def tag_srgb(path):
    # Some Photoshop versions only write XMP on PNG saveAs; inject a standard sRGB chunk for explicit color interpretation.
    # Only apply to pixels already converted to standard sRGB in Photoshop; does not re-encode the image.
    with path.open("rb") as stream:
        stream.seek(8)
        while True:
            length, kind = struct.unpack(">I4s", stream.read(8))
            if kind in (b"sRGB", b"iCCP"):
                return False
            stream.seek(length + 4, 1)
            if kind == b"IEND":
                break
    payload = b"\x01"
    chunk = struct.pack(">I", len(payload)) + b"sRGB" + payload
    chunk += struct.pack(">I", zlib.crc32(b"sRGB" + payload) & 0xFFFFFFFF)
    temporary = path.with_name(path.name + ".tagged")
    try:
        with path.open("rb") as source, temporary.open("xb") as destination:
            destination.write(source.read(33))  # PNG signature and IHDR chunk.
            destination.write(chunk)
            shutil.copyfileobj(source, destination)
        os.replace(temporary, path)
    finally:
        temporary.unlink(missing_ok=True)
    return True


def diagnose(config, run_dir, log):
    with log.timing("Environment Diagnostics"):
        log("info", "System Info", "Current environment", system=platform.platform(), architecture=platform.machine(),
            python=sys.version, executable=sys.executable, mac_validation="Pending macOS hardware verification")
        if sys.platform == "darwin":
            for command in (["/usr/bin/sw_vers"], ["/usr/bin/uname", "-m"]):
                result = subprocess.run(command, capture_output=True, text=True, timeout=10)
                log("info", "System Info", result.stdout.strip(), stderr=result.stderr, returncode=result.returncode)
        invoke_bridge(config, run_dir / "unused.jsx", run_dir, log, probe=True)
        log("info", "Automation Permission", "The current host app successfully sent a read-only probe script and received a response. This applies only to the current host app and user.")


def execute(args, config, run_dir, log):
    with log.timing("Input Validation"):
        psd = Path(args.psd).expanduser().resolve(strict=True)
        excel = Path(args.excel).expanduser().resolve(strict=True)
        output = Path(args.out).expanduser().resolve()
        output_format = config["output"]["format"]
        if psd.suffix.lower() != ".psd" or excel.suffix.lower() != ".xlsx" or output.suffix.lower() != "." + output_format:
            raise ValueError("Inputs must be PSD and XLSX files, and output extension must match the configured format")
        if output.exists():
            raise FileExistsError("Output file already exists; please choose a different filename: " + str(output))
        output.parent.mkdir(parents=True, exist_ok=True)
        before = file_hash(psd)
        log("info", "Input Validation", "Source PSD hash", path=str(psd), sha256=before)
    with log.timing("Read Excel"):
        target, entries = read_excel(excel, args.lang, config, log)
    with log.timing("Connection Probe"):
        invoke_bridge(config, run_dir / "unused.jsx", run_dir, log, probe=True)
    staging = output.parent / (".piclingo-" + run_dir.name + "." + output_format)
    request = {
        "action": "translate", "input": str(psd), "output": str(staging), "target": target,
        "entries": entries, "config": config,
        "event_file": str(run_dir / "photoshop.jsonl"), "result_file": str(run_dir / "result.json"),
        "started_file": str(run_dir / "started.txt"),
        "deadline": int((time.time() + config["photoshop"]["task_timeout_seconds"] - 2) * 1000)
    }
    driver = make_driver(request, run_dir)
    result = None
    published = False
    try:
        with log.timing("Photoshop Processing"):
            invoke_bridge(config, driver, run_dir, log)
            result_path = run_dir / "result.json"
            if not result_path.exists():
                raise RuntimeError("Script did not produce a result; check Photoshop logs and script loading errors")
            result = json.loads(result_path.read_text(encoding="utf-8-sig"))
            if not result["ok"]:
                raise RuntimeError("%s: %s" % (result.get("failed_step"), result.get("error")))
        with log.timing("Output Verification"):
            dimensions = result["dimensions"]
            if output_format == "png" and list(inspect_png(staging)) != dimensions:
                raise ValueError("PNG dimensions do not match the source PSD")
            if output_format == "png" and config["output"]["color_profile"] == "sRGB IEC61966-2.1":
                tagged = tag_srgb(staging)
                inspect_png(staging)
                log("info", "Color Tagging", "Verified standard sRGB color profile", added_srgb_chunk=tagged)
            if file_hash(psd) != before:
                raise RuntimeError("Source PSD hash changed during processing; check for external modifications")
            # Exclusive creation prevents concurrent overwrites; only mark success after copy completes, and clean up partial files on failure.
            created = False
            try:
                with output.open("xb") as destination:
                    created = True
                    with staging.open("rb") as source:
                        shutil.copyfileobj(source, destination)
                    destination.flush()
                    os.fsync(destination.fileno())
            except BaseException:
                if created:
                    output.unlink(missing_ok=True)
                raise
            published = True
            log("info", "Export Complete", output_format.upper() + " generated", output=str(output), dimensions=dimensions,
                sha256=file_hash(output), report=str(run_dir / "report.json"))
    finally:
        unchanged = file_hash(psd) == before
        json_write(run_dir / "report.json", {"success": published, "input": str(psd), "output": str(output),
                   "language": target, "source_unchanged": unchanged, "photoshop": result,
                   "notes": ["Rich text mapped by proportional character ranges", "RTL is experimental and requires client sign-off"]})
        if not (ROOT / "runs" / "RECOVERY_REQUIRED.json").exists():
            staging.unlink(missing_ok=True)
        log("info" if unchanged else "error", "Source Integrity Check", "Source PSD verification completed", unchanged=unchanged)


def create_fixture(args, config, run_dir, log):
    folder = Path(args.make_fixture).expanduser().resolve()
    folder.mkdir(parents=True, exist_ok=True)
    fixture_paths = [folder / name for name in ("minimal-test-1layer.psd", "multi-layer-test-3layers.psd")]
    if any(path.exists() for path in fixture_paths):
        raise FileExistsError("Test PSD fixture already exists; please choose a different folder to prevent overwriting")
    request = {"action": "fixture", "folder": str(folder), "config": config,
               "event_file": str(run_dir / "photoshop.jsonl"), "result_file": str(run_dir / "result.json"),
               "started_file": str(run_dir / "started.txt"),
               "deadline": int((time.time() + config["photoshop"]["task_timeout_seconds"] - 2) * 1000)}
    with log.timing("Generate Test PSDs"):
        invoke_bridge(config, make_driver(request, run_dir), run_dir, log)
        result = json.loads((run_dir / "result.json").read_text(encoding="utf-8-sig"))
        if not result["ok"]:
            raise RuntimeError(result.get("error"))
        for path in fixture_paths:
            if not path.is_file():
                raise RuntimeError("Missing test fixture file: " + str(path))


def main():
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    parser = argparse.ArgumentParser(description="PicLingo PSD Phase 1 CLI")
    parser.add_argument("--config", type=Path, default=RESOURCE_ROOT / "config.json")
    parser.add_argument("--psd")
    parser.add_argument("--excel")
    parser.add_argument("--lang")
    parser.add_argument("--out")
    parser.add_argument("--diagnose", action="store_true")
    parser.add_argument("--make-fixture", metavar="DIR")
    args = parser.parse_args()
    if sum([args.diagnose, bool(args.make_fixture), bool(args.psd or args.excel or args.lang or args.out)]) != 1:
        parser.error("Choose exactly one operation: --diagnose, --make-fixture, or translation (--psd/--excel/--lang/--out)")
    if not args.diagnose and not args.make_fixture and not all([args.psd, args.excel, args.lang, args.out]):
        parser.error("Translation requires --psd, --excel, --lang, and --out")
    run_dir = ROOT / "runs" / (time.strftime("%Y%m%d-%H%M%S") + "-" + uuid.uuid4().hex[:8])
    run_dir.mkdir(parents=True)
    log = Journal(run_dir / "run.jsonl")
    print("Run log directory: " + str(run_dir), flush=True)
    try:
        with log.timing("Config Validation"):
            config = load_config(args.config.resolve())
            log("info", "Config Validation", "Loaded configuration", config=config)
        with photoshop_lock():
            if args.diagnose:
                diagnose(config, run_dir, log)
            elif args.make_fixture:
                create_fixture(args, config, run_dir, log)
            else:
                execute(args, config, run_dir, log)
        log("info", "Task Complete", "Success")
        return 0
    except BaseException as error:
        log("error", log.step, str(error), full_error=traceback.format_exc(),
            possible_causes=["Invalid input files or configuration", "Photoshop is not installed or COM registration is broken",
                             "Photoshop is busy or blocked by a modal dialog", "Automation permission was denied",
                             "Font, file path, or color profile is unavailable"])
        json_write(run_dir / "failure.json", {"step": log.step, "error": str(error), "traceback": traceback.format_exc()})
        return 130 if isinstance(error, KeyboardInterrupt) else 1


if __name__ == "__main__":
    sys.exit(main())

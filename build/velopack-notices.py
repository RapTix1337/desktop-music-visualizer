"""Writes the last part of THIRD-PARTY-NOTICES.txt: the libraries inside the programs of Velopack that are shipped.

Run it after changing the version of Velopack (needs Python 3.11 or newer and the internet):
    python build/velopack-notices.py
It only reads the source code of Velopack and of the libraries, and runs none of it.
"""
import io, json, re, subprocess, tarfile, textwrap, tomllib, zipfile
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

ROOT = Path(__file__).parent.parent
NOTICES = ROOT / "THIRD-PARTY-NOTICES.txt"
LINE = "=" * 100
HEADING = f"{LINE}\n7  Libraries inside Velopack\n{LINE}\n"
WINDOWS = {"target_os": "windows", "target_family": "windows", "target_env": "msvc", "target_arch": "x86_64",
           "target_pointer_width": "64", "target_vendor": "pc", "target_endian": "little"}


def fetch(address):
    # The curl of Windows, because Python gives up on outdated certificates that Windows still keeps.
    return subprocess.run(["curl", "-sSfL", "--retry", "3", "--max-time", "60", address], capture_output=True, check=True).stdout


def unpack(archive, wanted):
    """The text files of an archive whose path below its top folder matches, without writing anything to the disk."""
    with tarfile.open(fileobj=io.BytesIO(archive)) as tar:
        found = {member.name.partition("/")[2]: member for member in tar if member.isfile()}
        return {name: tar.extractfile(member).read().decode("utf-8", "replace") for name, member in found.items() if re.search(wanted, name)}


def for_windows(target):
    """Whether a library is needed on Windows, from a condition like cfg(all(windows, not(target_env = "gnu")))."""
    if not target.startswith("cfg("):
        return target == "x86_64-pc-windows-msvc"
    text = re.sub(r'(\w+)\s*=\s*"([^"]*)"', lambda m: str(WINDOWS.get(m[1]) == m[2]), target[4:-1])
    text = re.sub(r"\b(?!(?:all|any|not|True|False)\b)\w+\b", lambda m: str(m[0] == "windows"), text)
    text = re.sub(r"\b(all|any|not)\b", lambda m: "_" + m[1], text)
    if not re.fullmatch(r"(?:_all|_any|_not|True|False|[(),\s])+", text):
        raise ValueError(f"Not understood: {target}")
    return eval(text, {"__builtins__": {}, "_all": lambda *x: all(x), "_any": lambda *x: any(x), "_not": lambda x: not x})


def needed(manifest):
    """The names of the libraries that a Cargo.toml asks for on Windows."""
    tables = [manifest] + [table for target, table in manifest.get("target", {}).items() if for_windows(target)]
    return {(entry.get("package", name) if isinstance(entry, dict) else name) for table in tables for name, entry in table.get("dependencies", {}).items()}


def collect(commit):
    """All libraries that Velopack's programs for Windows are built from: name, version, licence, authors and licence files."""
    source = unpack(fetch(f"https://codeload.github.com/velopack/velopack/tar.gz/{commit}"), r"^(Cargo\.lock|src/(bins|l18n|lib-rust)/Cargo\.toml)$")
    locked = {}
    for package in tomllib.loads(source.pop("Cargo.lock"))["package"]:
        locked.setdefault(package["name"], []).append(package)
    own = {manifest["package"]["name"]: manifest for manifest in map(tomllib.loads, source.values())}

    def read(package):
        name, version = package["name"], package["version"]
        if name in own:
            return own[name], {}
        files = unpack(fetch(f"https://static.crates.io/crates/{name}/{name}-{version}.crate"),
                       r"(?i)^Cargo\.toml$|(^|/)(un)?(licen[sc]e|copying|notice|copyright)[^/]*$")
        return tomllib.loads(files.pop("Cargo.toml")), files

    seen, libraries, waiting = set(), [], [locked["velopack_bins"][0]]
    with ThreadPoolExecutor(16) as threads:
        while waiting:
            following = []
            for package, (manifest, files) in zip(waiting, threads.map(read, waiting)):
                about = manifest["package"]
                if package["name"] not in own:
                    libraries.append((package["name"], package["version"], about["license"], about.get("authors", []), files))
                names = needed(manifest)
                for entry in package.get("dependencies", []):
                    name, _, version = entry.partition(" ")
                    if name in names:
                        following += [p for p in locked[name] if not version or p["version"] == version]
            waiting = []
            for package in following:
                key = package["name"], package["version"]
                if key not in seen:
                    seen.add(key)
                    waiting.append(package)
    return sorted(libraries, key=lambda library: library[:2])


def plain(text):
    return re.sub(r"[^a-z0-9]+", " ", text.lower()).strip()


def choose(licence, files):
    """The files that apply if the MIT licence is taken wherever it is on offer. Notices about parts of others always stay."""
    others = r"(?i)apache|unlicense|copying|zlib|0bsd|cc0|bsd|gpl"
    if " AND " not in licence and "MIT" in licence and any("Permission is hereby granted, free of charge" in text for text in files.values()):
        return {name: text for name, text in files.items() if not re.search(others, name.split("/")[-1])}
    return {name: text for name, text in files.items() if "GNU GENERAL PUBLIC LICENSE" not in text[:200].upper()}


def write(version, libraries, webview):
    notices = NOTICES.read_text("utf-8").partition(HEADING)[0]
    mit = plain(re.search(r"Permission is hereby granted.*?DEALINGS IN THE\s+SOFTWARE\.", notices, re.S)[0])
    rows, texts, apache = [], {}, None
    for name, number, licence, authors, files in libraries:
        rights = []
        for text in choose(licence, files).values():
            if mit in plain(text) and len(plain(text)) < len(mit) + 400:
                before = text[:text.index("Permission")]
                rights += [line.strip() for line in before.splitlines() if re.match(r"(?i)\W*(copyright|©|\(c\))", line)]
            elif re.search(r"Apache License\s+Version 2\.0, January 2004", text):
                if apache is None or len(text) < len(apache):
                    apache = text  # the same terms in all of them, some with an example at the end
            else:
                texts.setdefault(plain(text), (text, []))[1].append(name)
        rights = list(dict.fromkeys(rights)) or [", ".join(re.sub(r"\s*<.*?>", "", author) for author in authors) or f"The authors of {name}"]
        rows.append(f"  {name} {number} ({licence})\n" + "".join(f"      {right}\n" for right in rights))
    texts[plain(webview)] = webview, ["WebView2Loader of Microsoft, inside webview2-com-sys"]

    part = [HEADING, "\n", textwrap.dedent(f"""
        Update.exe, Setup.exe and the small program that starts the installed version come from Velopack {version}. They are built
        from the libraries below; a few of these may only be part of other programs of Velopack. Where a library offers a choice, it is used under the MIT licence, or if that is
        not on offer, under another one that is not the GPL. The MIT licence is in part 1, all others follow the list.

          Rust standard library with the libraries inside it, such as rustc-demangle (MIT OR Apache-2.0)
              Copyright (c) The Rust Project Developers
        """).lstrip("\n"), *rows]
    for text, names in sorted(((text, names) for text, names in texts.values()), key=lambda entry: entry[1]):
        part.append(f"\n{'-' * 100}\nFor {textwrap.fill(', '.join(dict.fromkeys(names)), 96)}\n\n{clean(text)}\n")
    part.append(f"\n{'-' * 100}\nApache License 2.0, for all libraries above that name it and not the MIT licence\n\n{clean(apache)}\n")
    NOTICES.write_text(notices + "".join(part), "utf-8", newline="\n")
    print(f"{len(libraries)} libraries, {len(texts) + 1} texts, {NOTICES.stat().st_size // 1024} KB")


def clean(text):
    return "\n".join(line.rstrip() for line in text.replace("\r", "").strip("\n\ufeff").splitlines())


if __name__ == "__main__":
    version = re.search(r'Include="Velopack" Version="([^"]+)"', (ROOT / "src/MusicVisualizer.App/MusicVisualizer.App.csproj").read_text("utf-8"))[1]
    index = json.loads(fetch("https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/index.json"))["versions"]
    webview = [v for v in index if "-" not in v][-1]
    with zipfile.ZipFile(io.BytesIO(fetch(f"https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/{webview}/microsoft.web.webview2.{webview}.nupkg"))) as package:
        webview = package.read("LICENSE.txt").decode("utf-8-sig")
    commit = re.search(r'commit="([0-9a-f]{40})"', fetch(f"https://api.nuget.org/v3-flatcontainer/velopack/{version}/velopack.nuspec").decode("utf-8-sig"))[1]
    write(version, collect(commit), webview)

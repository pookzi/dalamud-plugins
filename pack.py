"""Builds every plugin and writes the files the plugin installer reads.

python pack.py <github owner> <github repository>
"""
import json, pathlib, shutil, subprocess, sys, time

owner, repo = sys.argv[1:3]
here = pathlib.Path(__file__).resolve().parent
raw = f"https://raw.githubusercontent.com/{owner}/{repo}/main"
old = {p["InternalName"]: p for p in json.loads((here / "repo.json").read_text())} if (here / "repo.json").exists() else {}
entries = []
for project in sorted(here.glob("*/*.csproj")):
    name = project.stem
    subprocess.run(["dotnet", "build", "-c", "Release", str(project)], check=True)
    built = project.parent / "bin" / "Release" / name
    out = here / "plugins" / name
    out.mkdir(parents=True, exist_ok=True)
    manifest = json.loads((built / f"{name}.json").read_text())
    before = old.get(name, {})
    same = before.get("AssemblyVersion") == manifest["AssemblyVersion"]
    shutil.copy(built / "latest.zip", out / "latest.zip")
    link = f"{raw}/plugins/{name}/latest.zip"
    manifest |= {
        "RepoUrl": f"https://github.com/{owner}/{repo}",
        "IconUrl": f"{raw}/{name}/images/icon.png",
        "LastUpdate": before["LastUpdate"] if same else int(time.time()),
        "DownloadLinkInstall": link,
        "DownloadLinkUpdate": link,
        "DownloadLinkTesting": link,
    }
    entries.append(manifest)
(here / "repo.json").write_text(json.dumps(entries, indent=2, ensure_ascii=False) + "\n")
readme = here / "README.md"
readme.write_text(readme.read_text().replace("@REPO_JSON@", f"{raw}/repo.json"))

from pathlib import Path
from zipfile import ZipFile,ZIP_DEFLATED
from hashlib import sha256
import shutil
base=Path(__file__).parent
release=base/"release"
app=release/"VD-Studio-0.9.3"
files=[]
def pack(name,root,items):
    file=release/(name+".zip")
    with ZipFile(file,"w",ZIP_DEFLATED,compresslevel=6) as z:
        for p in sorted(items):
            if p.is_file(): z.write(p,p.relative_to(root))
    with ZipFile(file) as z:
        assert z.testzip() is None
        assert not any(n.endswith(('.vdproj','.log','.trx')) for n in z.namelist())
    files.append(file)
    print(name,round(file.stat().st_size/2**20,2),"MiB")
for p in (base/"docs").glob("*.md"):
    (app/(p.stem+".txt")).write_text(p.read_text("utf-8-sig"),encoding="utf-8-sig")
pack("VD-Studio-0.9.3-win-x64",release,app.rglob("*"))
src=[base/f for f in [".editorconfig",".gitignore","README.md","build.ps1","env.ps1","package.py","templates.py","icon.py"]]
for name in ["Studio","Tests","docs"]:
    src.extend(x for x in (base/name).glob("*") if x.suffix in {".cs",".csproj",".xaml",".ico",".png",".html",".py",".md"})
pack("VD-Studio-0.9.3-source",base,src)
with (release/"SHA256-0.9.3.txt").open("w",encoding="utf8") as out:
    for p in [app/"VD Studio.exe"]+files:
        with p.open('rb') as src:
            h=sha256()
            while buf:=src.read(1048576):h.update(buf)
            out.write(h.hexdigest()+'  '+p.name+'\n')

"""Read the outputs of --verify. Use one or more separate synthetic directories."""
import csv
import json
import struct
import sys
import xml.etree.ElementTree as ET
from pathlib import Path
from zipfile import ZipFile
import openpyxl
import pymupdf

def read_case(path):
    with ZipFile(path) as archive:
        return json.loads(archive.read('project.json'))

def verify(root):
    assert (root/'ok.txt').read_text().endswith('OK')
    with (root/'layout.csv').open(encoding='utf8') as f:
        rows=list(csv.reader(f))
    sizes={96:(1280,830),120:(1190,780),144:(1024,700),192:(960,600)}
    assert len(rows)==(144 if 'quality' in str(root) else 36)
    assert len(set((r[0],r[1]) for r in rows))==len(rows)
    for dpi,page,overflow,viewport,actual,toolbar in rows:
        assert float(overflow)<1 and float(actual)<=float(viewport)+1 and float(toolbar)<78
        path=root/(('' if dpi=='96' else dpi+'-')+page+'.png')
        with path.open('rb') as f:
            image=f.read(24)
        assert image[:8]==b'\x89PNG\r\n\x1a\n'
        assert struct.unpack('>II',image[16:24])==tuple(x*int(dpi)//96 for x in sizes[int(dpi)])
    after=read_case(root/'roundtrip.vdproj')
    assert after['Version']==3
    if (root/'input.vdproj').exists():
        before=read_case(root/'input.vdproj')
        for k in ['Name','Active','Parts','Maps']:
            assert before[k]==after[k]
        for a,b in zip(before['Cases'],after['Cases'],strict=True):
            assert a['V'].items()<=b['V'].items() and a['Raw']==b['Raw']
            assert a['Results'].keys()==b['Results'].keys()
            for key,t in a['Results'].items():
                for k in ['Head','Rows','Note','Input']:
                    if k == 'Input' and t[k] is not None:
                        assert t[k].items() <= b['Results'][key][k].items()
                    else:
                        assert t[k]==b['Results'][key][k]
                if before['Version']==1 or (before['Version']==2 and key=='瞬态' and (t['Input'] or a['V']).get('handlingModel')=='14 DOF'):
                    assert b['Results'][key]['Revision']==-1
            print(f"schema {before['Version']} to 3: {len(a['V'])} fields / {len(a['Results'])} records")
        if before['Cases'][before['Active']]['Results']:
            assert ET.parse(root/'chart.svg').getroot().tag.endswith('svg')
    else:
        assert not any(after['Cases'][0][k] for k in ['V','Raw','Results']) and not after['Parts']
    with pymupdf.open(root/'report.pdf') as doc:
        sheets=openpyxl.load_workbook(root/'report.xlsx',read_only=True)
        assert 'VD STUDIO' in doc[0].get_text()
        assert len(sheets.sheetnames)==len(after['Cases'][after['Active']]['Results'])+2
        print(root.name,len(rows),'views',len(doc),'pages',sum(len(z.get_images()) for z in doc),'figures',len(sheets.sheetnames),'sheets')
        sheets.close()
    if (root/'input-ms.txt').exists():
        print('mean layout (ms)',(root/'input-ms.txt').read_text())
for root in sys.argv[1:] or ['build/quality']:
    verify(Path(root))

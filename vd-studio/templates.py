from pathlib import Path
from openpyxl import Workbook
from openpyxl.styles import Font,PatternFill,Alignment
from openpyxl.utils import get_column_letter
from openpyxl.worksheet.datavalidation import DataValidation
from openpyxl.comments import Comment
import csv,re,json,sys,shutil,xml.etree.ElementTree as ET
from zipfile import ZipFile,ZIP_DEFLATED
root=Path(__file__).parent
target=root/'release'/'VD-Studio-0.9.3'
folder=target/'空白模板'
folder.mkdir(parents=True,exist_ok=True)
def sheet(name,cols,rows=()):
    with (folder/(name+'.csv')).open('w',encoding='utf-8-sig',newline='') as f:
        w=csv.writer(f);w.writerow(cols);w.writerows(rows)
    wb=Workbook();ws=wb.active;ws.title=name
    ws.append(cols)
    for row in rows:ws.append(row)
    ws.freeze_panes="B2"
    for i,c in enumerate(cols):
        letter=get_column_letter(i+1)
        ws.column_dimensions[letter].width=32 if c=='说明' else max(18,len(c)*2+5)
    for row in ws.iter_rows(min_row=1,max_row=max(18,len(rows)+1)):
        for cell in row:
            head=cell.row==1
            cell.font=Font(name="Microsoft YaHei",size=10,bold=head,color="FFFFFF" if head else ("1166C3" if cell.value is None or cell.value=='' else "26364C"))
            cell.fill=PatternFill("solid",fgColor="145FC2" if head else ("F0F6FF" if cell.row%2==0 else "FAFCFF"))
            cell.alignment=Alignment(vertical="center")
    ws.row_dimensions[1].height=28
    if name=='零件库':
        check=DataValidation(type='list',formula1='"弹簧,减振器,防倾杆,轮胎,材料"')
        ws.add_data_validation(check);check.add('A2:A10000')
    wb.save(folder/(name+'.xlsx'))
points=json.loads(re.search(r'Points\s*=\s*(\[.*?\]);',(root/'Studio/Kinematics.cs').read_text('utf8'),re.S)[1])
sheet('单角硬点',['硬点','X mm','Y mm','Z mm'],[[v,'','',''] for v in points])
labels='curb 整备质量kg|driver 车手kg|L 轴距mm|tf 前轮距mm|tr 后轮距mm|h 质心高mm|cg 簧上质心距前轴mm|Ix 侧倾惯量kg·m²|Iy 俯仰惯量kg·m²|radius 自由半径mm|loaded 静载半径mm|clear 静态离地mm|previewSpeed 载荷预览车速km/h|rollingRadius 有效滚动半径mm|bf 前杆轮端N·m/°|br 后杆轮端N·m/°|minclear 最低离地mm|maxtravel 最大绝对行程mm|maxload 轮荷上限N'
rows=[[k,'',name] for k,name in (s.split(' ',1) for s in labels.split('|'))]
for corner in ('FL','FR','RL','RR'):
    for k,n in dict(w="含车手轮荷质量kg",u="簧下质量kg",kt="轮胎垂向刚度N/mm",ct="轮胎阻尼N·s/m",f="目标偏频Hz",r="MR轮跳/弹簧行程",z="目标阻尼比",travel="压缩行程mm",stop="限位刚度N/mm").items():
        rows.append([corner+k,'',corner+' '+n])
sheet("整车参数",["字段","数值","说明"],rows)
symmetric=[r for r in rows if not r[0].startswith(("FR","RR")) and r[0] not in {"FLw","RLw","cg"}]
symmetric[2:2]=[["frontPct","","前轴静载占比 %"],["Iz","","横摆惯量 kg·m²"]]
sheet("轴荷设计",["字段","数值","说明"],symmetric)
sheet("赛道采集","Time FL FR RL RR Ax Ay Az Roll Pitch WheelLoad Speed".split())
sheet("台架时序",["Time","Velocity","Force"])
sheet("台架曲线",["Velocity_mm_s","Force_N"])
sheet("四轮轮迹",["Time_s","FL_mm","FR_mm","RL_mm","RR_mm"])
sheet("零件库",["类别","型号","数值","单位","备注"])
sheet("气动MAP",["车速km/h","总下压力N","前轴百分比"])
sheet("轮端能力",["车速_kmh","牵引力_N","制动力_N"])
sheet("赛项路线",["累计距离_m","有符号曲率_1每米"])
sheet("轮胎力网格",["Fz_N","alpha_deg","kappa","gamma_deg","Fx_N","Fy_N","Mz_Nm"])
sheet("部件清单",["名称","质量 kg","距前轴 mm","Y mm","Z mm","类别"])
sheet("转角时序",["time_s","steering_deg"])
notices=target/'Licenses';notices.mkdir(exist_ok=True)
cache=root/'.cache/packages'
files=json.loads((root/'Studio/obj/project.assets.json').read_text('utf-8-sig'))['libraries']
lines=['VD Studio third-party dependencies','']
for entry in files.values():
    if 'path' not in entry:continue
    lib=cache/entry['path']
    el=ET.parse(next(lib.glob('*.nuspec'))).find('{*}metadata')
    def get(k):return el.findtext('{*}'+k,default='')
    lines.append(' | '.join([get('id'),get('version'),get('license'),get('copyright') or get('authors'),get('projectUrl')]))
    for f in lib.glob('*otices*txt'):shutil.copy(f,notices/(get('id')+'.txt'))
for rt in ['microsoft.netcore.app.runtime.win-x64','microsoft.windowsdesktop.app.runtime.win-x64']:
    path=next((cache/rt).iterdir())
    for item in path.iterdir():
        if item.name.upper().startswith(('LICENSE','THIRD-PARTY')):
            shutil.copy(item,notices/(rt+'-'+item.name))
apache=Path(sys.base_prefix)/'Lib/site-packages/pip/_vendor/packaging/LICENSE.APACHE'
shutil.copy(apache,notices/'Apache-2.0.txt')
(notices/'Dependencies.txt').write_text('\n'.join(lines),encoding='utf-8-sig')
for file in (root/'docs').glob('*.md'):shutil.copy(file,target/(file.stem+'.txt'))

from PIL import Image,ImageDraw
im=Image.new('RGBA',(256,256))
d=ImageDraw.Draw(im)
d.rounded_rectangle((0,0,255,255),58,'#126cf2')
for i in range(230):
    x=i+13
    h=128
    import math
    if 44<x<212:h+=69*math.sin((x-44)*math.pi/84)*math.sin((x-44)*math.pi/168)
    d.ellipse((x-8,h-8,x+8,h+8),'white')
im.save("Studio/studio.ico",sizes=[(s,s) for s in (16,24,32,48,64,128,256)])

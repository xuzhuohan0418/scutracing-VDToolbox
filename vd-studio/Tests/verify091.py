"""Independent vectorized reference for synthetic MF data, static balance and yaw gain."""
from pathlib import Path
import numpy as np
import os

root = Path(os.environ.get('VD_091', Path(__file__).resolve().parents[1] / 'build/quality'))
def read(name):
    return np.genfromtxt(root / (name+'.csv'),skip_header=1,delimiter=',',encoding='utf-8-sig')
def check(label,obs,ref,limit):
    err = float(np.max(np.abs(obs-ref))/np.max(np.abs(ref)))
    print(f'{label}: {err:.8g} relative')
    assert np.isfinite(err) and err < limit, (label,err)

v,z,alpha,k,fx,fy=read('mf').T
assert len(v)==675 and set(v)=={6,61,62}
a=np.radians(alpha)
df=(z-800.)/800.
# atan identities replace cosine attenuation and the sine of a doubled angle
def reference(d,c,e,gradient,x):
    u=x*gradient/(c*d)
    return d*np.sin(c*np.arctan((1-e)*u+e*np.arctan(u)))
x=reference(z*(1.4-.12*df),1.7,.1,20*z,k)/np.hypot(1,8*a)
y=reference(z*(1.5-.2*df),1.3,-.2,22*z/(1+(z/1600)**2),a)/np.hypot(1,6*k)
for version in np.unique(v):
    keep=(v==version)
    check(f'{version:g} Fx',fx[keep],x[keep],1.e-8)
    check(f'{version:g} Fy',fy[keep],y[keep],1.e-8)

trim=read('steady')[-1]
final=read('transient')[-1]
mass,g,speed,wb=300,9.80665,49/3.6,1.7
check('neutral steer yaw',trim[4],speed*1.1/wb,.01)
def roll(t,m,f,arb):
    suspension=.5*(m*(2*np.pi*f)**2)*t**2+np.degrees(arb)
    return 1/(1/suspension+2/(170000*t**2))
gradient=np.degrees(mass*g*.26/(roll(1.29,57,2.3,95)+roll(1.27,69,2.5,80)))
check('roll per g',trim[7],gradient,1.e-8)
for label,i,j in [('yaw',6,4),('ay',8,1),('roll',10,6)]:
    check(label+' 14DOF/trim',final[i],trim[j],.02)
print('steady yaw/ay/roll',trim[[4,1,6]])
print('14 DOF yaw/ay/roll',final[[6,8,10]])

"""独立线性模型校核。只读 xUnit 生成的合成试验输出。"""
from pathlib import Path
import numpy as np
from scipy.integrate import solve_ivp
base=Path(__file__).resolve().parents[1]/'build'/'case'
data=np.loadtxt(base/'bode.csv',delimiter=',',skiprows=1,encoding='utf-8-sig')
ms,mu,kt=70,15,180000
k=ms*(2*np.pi*2.2)**2
c=2*.29*np.sqrt(ms*k)
K=np.array([[k,-k],[-k,k+kt]])
C=np.array([[c,-c],[-c,c]])
M=np.diag([ms,mu])
val=[]
for f in data[:,0]:
    w=2*np.pi*f
    z,u=np.linalg.solve(K+1j*w*C-w*w*M,[0,kt])
    val.append([abs(z),np.angle(z,deg=True),abs(z)*w*w*.001,abs(u-z),abs(kt*(1-u))*.001,abs(u)])
relative=np.max(abs(data[:,1:7]-val)/np.maximum(abs(np.array(val)),1e-10))
print("FRF max relative error",relative)
assert relative<.001
# 对称整车折算成每侧 4 自由度半车，正俯仰抬头。独立装配质量、刚度和阻尼矩阵。
J=np.array([[1,.88,-1,0],[1,-.88,0,-1]])
M=np.diag([140,60,mu,mu])
K=k*J.T@J+np.diag([0,0,kt,kt])
C=c*J.T@J
A=np.block([[np.zeros((4,4)),np.eye(4)],[-np.linalg.solve(M,K),-np.linalg.solve(M,C)]])
def fun(t,x):
    road=.004*np.sin(2*np.pi*4*np.maximum([t,t-1.76/25],0))
    return A@x+np.r_[np.zeros(6),road*kt/mu]
rk=np.genfromtxt(base/'rk.csv',delimiter=',',skip_header=1,encoding='utf-8-sig')
ans=solve_ivp(fun,(0,rk[-1,0]),np.zeros(8),method='DOP853',t_eval=rk[:,0],rtol=1e-11,atol=1e-13,max_step=.0005)
acc=np.array([fun(t,x)[4] for t,x in zip(ans.t,ans.y.T)])
err=np.linalg.norm(rk[:,2]-acc)/np.linalg.norm(acc)
print("Acceleration normalized L2 error",err)
print("Roll max abs deg",abs(rk[:,4]).max())
assert err<.001


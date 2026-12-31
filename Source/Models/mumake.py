#!/usr/bin/env python3
# mumake.py <folder> : writes the models that Equipment.cfg uses: the planter, the fish tank, the workshop desk, and four closed cabinets for on a wall. Plain boxes, tubes and flat faces.
# Unity axes: x right, y up, z to the front. Origin in the middle of the footprint, on the floor. For the cabinets: in the middle of the back, on the wall.
import struct, sys, math
ATLAS={'green':{n:(i%4,i//4,1) for i,n in enumerate(['wood','soil','gravel','clay','metal','white','pipe','blue','lamp','panel','rock','rubber','grow','rail','bag','label'])},
    'shop':{**{n:(c,r,1) for n,c,r in [('steel',0,0),('red',1,0),('peg',2,0),('wood',3,0),('metal',0,1),('white',1,1),('pipe',2,1),('rail',3,1),('rubber',0,2),('hazard',1,2),('panel',0,3),('lamp',1,3)]},'print':(2,2,2)}} # the drawing is twice as big
CELLS=dict(ATLAS['green'])
def use(name): CELLS.clear(); CELLS.update(ATLAS[name])
def s(t): b=t.encode(); return bytes([len(b)])+b
i=lambda *v: struct.pack('<%di'%len(v),*v); f=lambda *v: struct.pack('<%df'%len(v),*v)
class Part:
    def __init__(self,name,mat): self.name,self.mat,self.v,self.n,self.u,self.t=name,mat,[],[],[],[]
    def face(self,pts,uv,n=None):
        a,b,c=pts[0],pts[1],pts[2]; e1=[b[k]-a[k] for k in range(3)]; e2=[c[k]-a[k] for k in range(3)]
        m=[e1[1]*e2[2]-e1[2]*e2[1],e1[2]*e2[0]-e1[0]*e2[2],e1[0]*e2[1]-e1[1]*e2[0]]; l=math.sqrt(sum(x*x for x in m)) or 1; m=[x/l for x in m]
        k=len(self.v); self.v+=pts; self.u+=uv; self.n+=n or [m]*len(pts)
        for j in range(1,len(pts)-1): self.t+=[k,k+j,k+j+1]
def cell(name,u,v): # u, v from 0 to 1 inside a cell, a bit off its edge
    cx,cy,k=CELLS[name]; e=.02/k; u=e+u*(1-2*e); v=e+v*(1-2*e); return ((cx+u*k)/4,1-(cy+(1-v)*k)/4)
def quad(p,name,a,b,c,d,ru=1,rv=1): p.face([a,b,c,d],[cell(name,0,0),cell(name,0,rv),cell(name,ru,rv),cell(name,ru,0)]) # clockwise from the front, starting bottom left
def box(p,name,lo,hi,skip='',size=.36): # size: how many metres one texture covers
    x0,y0,z0=lo; x1,y1,z1=hi; w,h,d=[min(1,x/size) for x in (x1-x0,y1-y0,z1-z0)]
    if 'f' not in skip: tiles(p,name,(x1,y0,z1),(-(x1-x0),0,0),(0,y1-y0,0),size)
    if 'b' not in skip: tiles(p,name,(x0,y0,z0),(x1-x0,0,0),(0,y1-y0,0),size)
    if 'l' not in skip: tiles(p,name,(x0,y0,z1),(0,0,-(z1-z0)),(0,y1-y0,0),size)
    if 'r' not in skip: tiles(p,name,(x1,y0,z0),(0,0,z1-z0),(0,y1-y0,0),size)
    if 't' not in skip: tiles(p,name,(x0,y1,z0),(x1-x0,0,0),(0,0,z1-z0),size)
    if 'd' not in skip: tiles(p,name,(x0,y0,z1),(x1-x0,0,0),(0,0,-(z1-z0)),size)
def tiles(p,name,o,a,b,size): # a flat piece from o along a and b, cut up so that the texture isn't stretched. Seen from the front, a goes right and b up.
    la=math.sqrt(sum(x*x for x in a)); lb=math.sqrt(sum(x*x for x in b)); na=max(1,math.ceil(la/size-1e-6)); nb=max(1,math.ceil(lb/size-1e-6))
    at=lambda u,v: tuple(o[k]+a[k]*u+b[k]*v for k in range(3))
    for q in range(na):
        for r in range(nb):
            u0,u1=q/na,(q+1)/na; v0,v1=r/nb,(r+1)/nb; quad(p,name,at(u0,v0),at(u0,v1),at(u1,v1),at(u1,v0),min(1,la/na/size),min(1,lb/nb/size))
def tube(p,name,a,b,r,sides=10,caps=True):
    d=[b[k]-a[k] for k in range(3)]; l=math.sqrt(sum(x*x for x in d)); d=[x/l for x in d]; up=(0,1,0) if abs(d[1])<.9 else (1,0,0)
    x=[up[1]*d[2]-up[2]*d[1],up[2]*d[0]-up[0]*d[2],up[0]*d[1]-up[1]*d[0]]; m=math.sqrt(sum(k*k for k in x)); x=[k/m for k in x]; y=[d[1]*x[2]-d[2]*x[1],d[2]*x[0]-d[0]*x[2],d[0]*x[1]-d[1]*x[0]]
    ring=[[x[k]*math.cos(2*math.pi*j/sides)+y[k]*math.sin(2*math.pi*j/sides) for k in range(3)] for j in range(sides)]
    P=lambda e,n: tuple(e[k]+n[k]*r for k in range(3))
    for j in range(sides):
        n0,n1=ring[j],ring[(j+1)%sides]; p.face([P(a,n0),P(a,n1),P(b,n1),P(b,n0)],[cell(name,j/sides,0),cell(name,(j+1)/sides,0),cell(name,(j+1)/sides,1),cell(name,j/sides,1)],[n0,n1,n1,n0])
    if caps:
        p.face([P(b,n) for n in ring],[cell(name,.5+.4*math.cos(2*math.pi*j/sides),.5+.4*math.sin(2*math.pi*j/sides)) for j in range(sides)]); p.face([P(a,n) for n in reversed(ring)],[cell(name,.5+.4*math.cos(2*math.pi*j/sides),.5+.4*math.sin(2*math.pi*j/sides)) for j in range(sides)])
def rock(p,c,r,seed): # a lumpy stone, half in the gravel
    import random; q=random.Random(seed); rows=[]; 
    for a in range(5):
        th=math.pi/2*a/4; rows.append([(c[0]+r*math.cos(th)*math.cos(2*math.pi*j/8)*(.8+.4*q.random()),c[1]+r*.75*math.sin(th)*(.85+.3*q.random()),c[2]+r*math.cos(th)*math.sin(2*math.pi*j/8)*(.8+.4*q.random())) for j in range(8)])
    rows[4]=[rows[4][0]]*8
    for a in range(4):
        for j in range(8):
            k=(j+1)%8; pts=[rows[a][j],rows[a+1][j],rows[a+1][k],rows[a][k]]
            if a==3: pts=pts[:2]+pts[3:]
            p.face(pts,[cell('rock',j/8,a/4),cell('rock',j/8,(a+1)/4),cell('rock',(j+1)/8,(a+1)/4),cell('rock',(j+1)/8,a/4)][:len(pts)])
def sheet(p,half,a,b,c,d): # glass or water, in the small texture
    u=.25 if half=='glass' else .75; p.face([a,b,c,d],[(u,.5)]*4)
def write(path,name,parts,atlas='green',solid=None): # solid: (size, middle) of a box you can bump into, for what also stands outside a cabin
    MATS=[('fbi '+atlas,'KSP/Specular',0),('fbi light' if atlas=='green' else 'fbi '+atlas+' light','KSP/Unlit',0),('fbi glass','KSP/Alpha/Translucent Specular',1)]
    def node(n,body): return s(n)+f(0,0,0, 0,0,0,1, 1,1,1)+body
    def mesh(p):
        b=i(13,len(p.v),1)+i(14)+b''.join(f(*v) for v in p.v)+i(15)+b''.join(f(*u) for u in p.u)+i(17)+b''.join(f(*n) for n in p.n)
        tan=[]
        for n in p.n: t=(n[2],0,-n[0]) if abs(n[1])<.9 else (1,0,0); l=math.sqrt(sum(x*x for x in t)) or 1; tan.append((t[0]/l,t[1]/l,t[2]/l,-1))
        return b+i(18)+b''.join(f(*t) for t in tan)+i(19,len(p.t))+i(*p.t)+i(22)
    body=b''
    for p in parts: body+=i(0)+node(p.name,i(24)+s('Untagged')+i(0)+i(7)+mesh(p)+i(8)+bytes([1,1])+i(1,p.mat)+i(1))
    if solid: body+=i(0)+node('collider',i(24)+s('Untagged')+i(0)+i(28)+bytes([0])+f(*solid[0])+f(*solid[1])+i(1))
    mats=[MATS[k] for k in range(max(p.mat for p in parts)+1)] # KSP trips over materials that nothing uses
    m=i(10,len(mats))
    for n,sh,tex in mats:
        props=[('_MainTex',4,i(tex)+f(1,1,0,0))]
        if sh!='KSP/Unlit': props+=[('_SpecColor',0,f(.5,.5,.5,1) if tex else f(.18,.18,.18,1)),('_Shininess',3,f(.6 if tex else .25))]
        if tex: props+=[('_Color',0,f(1,1,1,1)),('_Opacity',3,f(1))]
        elif sh=='KSP/Unlit': props+=[('_Color',0,f(1,1,1,1))]
        m+=s(n)+s(sh)+i(len(props))+b''.join(s(a)+i(t)+b for a,t,b in props)
    names=['fbi-'+atlas+'.png','fbi-green-glass.png'][:max(tex for n,sh,tex in mats)+1]; t=i(12,len(names))+b''.join(s(n)+i(0) for n in names)
    open(path,'wb').write(i(76543,5)+s(name)+node(name,i(24)+s('Untagged')+i(0)+body+m+t+i(1)))
W,D=.36,.21
def lamp(p,light,foot,top): # two posts at the back and a flat lamp over the plants
    for x in (-W+.022,W-.022): box(p,'metal',(x-.007,foot,-D+.008),(x+.007,top,-D+.022))
    box(p,'white',(-W+.01,top-.004,-D+.006),(W-.01,top+.02,.05)); box(p,'metal',(-W+.05,top+.02,-.13),(W-.05,top+.028,-.02))
    tiles(light,'lamp',(-W+.03,top-.0045,.04),(2*W-.06,0,0),(0,0,-(D+.02)),.4)
def garden():
    p,l=Part('garden',0),Part('garden lamp',1); h=.2
    box(p,'wood',(-W,.012,-D),(W,h,D),skip='td',size=.42); box(p,'rubber',(-W+.02,0,-D+.02),(W-.02,.012,D-.02))
    r=.018 # the edge you see from above, and the soil in it
    for a,b in (((-W,-D),(W,-D+r)),((-W,D-r),(W,D)),((-W,-D+r),(-W+r,D-r)),((W-r,-D+r),(W,D-r))): tiles(p,'wood',(a[0],h,a[1]),(b[0]-a[0],0,0),(0,0,b[1]-a[1]),.42)
    y=h-.022
    tiles(p,'wood',(W-r,y,-D+r),(-(2*W-2*r),0,0),(0,h-y,0),.42); tiles(p,'wood',(-W+r,y,D-r),(2*W-2*r,0,0),(0,h-y,0),.42); tiles(p,'wood',(-W+r,y,-D+r),(0,0,2*D-2*r),(0,h-y,0),.42); tiles(p,'wood',(W-r,y,D-r),(0,0,-(2*D-2*r)),(0,h-y,0),.42)
    tiles(p,'soil',(-W+r,y,-D+r),(2*W-2*r,0,0),(0,0,2*D-2*r),.24)
    for x in (-W-.004,W-.026): # metal corners
        for z in (-D-.004,D-.026): box(p,'metal',(x,0,z),(x+.03,h+.004,z+.03))
    tube(p,'rubber',(-W+.04,y+.012,.0),(W-.04,y+.012,.0),.006,8); tube(p,'rubber',(-W+.04,y+.012,.0),(-W+.04,y+.012,-D+.02),.006,8); tube(p,'pipe',(-W+.04,y+.012,-D+.03),(-W+.04,h+.05,-D+.03),.007,8) # water for the plants
    box(p,'metal',(W-.16,.075,D),(W-.05,.145,D+.008),skip='b'); quad(p,'panel',(W-.055,.08,D+.0085),(W-.055,.14,D+.0085),(W-.155,.14,D+.0085),(W-.155,.08,D+.0085))
    lamp(p,l,h,.585); return [p,l]
BED=(.5,.2,.115) # half as long, half as wide, how high
def gardenbed(): # long and low, its ends are flush so that a row of them looks like one bed
    p=Part('garden bed',0); w,d,h=BED; r=.02; y=h-.03
    box(p,'wood',(-w,.0,-d),(w,h,d),skip='td',size=.36)
    for a,b in (((-w,-d),(w,-d+r)),((-w,d-r),(w,d)),((-w,-d+r),(-w+r,d-r)),((w-r,-d+r),(w,d-r))): tiles(p,'wood',(a[0],h,a[1]),(b[0]-a[0],0,0),(0,0,b[1]-a[1]),.36)
    tiles(p,'wood',(w-r,y,-d+r),(-(2*w-2*r),0,0),(0,h-y,0),.36); tiles(p,'wood',(-w+r,y,d-r),(2*w-2*r,0,0),(0,h-y,0),.36); tiles(p,'wood',(-w+r,y,-d+r),(0,0,2*d-2*r),(0,h-y,0),.36); tiles(p,'wood',(w-r,y,d-r),(0,0,-(2*d-2*r)),(0,h-y,0),.36)
    tiles(p,'soil',(-w+r,y,-d+r),(2*w-2*r,0,0),(0,0,2*d-2*r),.24)
    for z in (-.09,.09): # two ridges of soil, a bit uneven, with a hose along each
        import random; q=random.Random(int(z*1000)); n=12; x0,x1=-w+r+.012,w-r-.012; step=(x1-x0)/n; top=[y+.024+.007*q.random() for k in range(n+1)]; mid=[z+.008*(q.random()-.5) for k in range(n+1)]; a,b=.075,.034
        ring=lambda k: [(x0+step*k,y,z+a),(x0+step*k,top[k],mid[k]+b),(x0+step*k,top[k],mid[k]-b),(x0+step*k,y,z-a)]
        for k in range(n):
            m,o=ring(k),ring(k+1); u0,u1=(k%3)/3,(k%3+1)/3
            for j,(v0,v1) in enumerate(((0,.3),(.3,.6),(.6,.9))): p.face([m[j],o[j],o[j+1],m[j+1]],[cell('soil',u0,v0),cell('soil',u1,v0),cell('soil',u1,v1),cell('soil',u0,v1)])
        for e,k in ((0,0),(1,n)): m=ring(k); m=m if e==0 else m[::-1]; p.face(m,[cell('soil',0,0),cell('soil',.2,.2),cell('soil',.5,.2),cell('soil',.7,0)])
        c=-1 if z<0 else 1; tube(p,'rubber',(-w+r,y+.03,z-c*.045),(w-r,y+.03,z-c*.045),.0055,8)
        for k in range(5): tube(p,'pipe',(-.4+.2*k,y+.0355,z-c*.045),(-.4+.2*k,y+.042,z-c*.045),.004,6)
    tube(p,'rubber',(-w+r+.006,y+.03,-.045),(-w+r+.006,y+.03,.045),.0055,8)
    for x in (-w,-.015,w-.03): # posts that hold the planks
        for z,f in ((-d-.012,'f'),(d,'b')): box(p,'wood',(x,0,z),(x+.03,h+.006,z+.012),skip=f,size=.36)
    for x in (-w,w-.03):
        for z in (-d-.006,d+.006):
            for k in (.03,.085): turn(p,'pipe',(x+.015,k,z*1.0+(.006 if z>0 else -.006)),(0,0,1 if z>0 else -1),[(0,.0055),(.002,.0055),(.002,0)],8)
    for x,z in ((-.455,-.02),(.03,-.02),(-.455,.165)): # what grows where
        tube(p,'metal',(x,y,z),(x,y+.075,z),.003,6); box(p,'white',(x-.022,y+.055,z+.002),(x+.022,y+.095,z+.006)); quad(p,'label',(x+.02,y+.057,z+.0065),(x+.02,y+.093,z+.0065),(x-.02,y+.093,z+.0065),(x-.02,y+.057,z+.0065))
    return [p]
def aquaponics():
    p,l,g=Part('aquaponics',0),Part('aquaponics lamp',1),Part('aquaponics glass',2); foot,rim=.035,.265; e=.008
    box(p,'metal',(-W,0,-D),(W,foot,D))
    for x in (-W,W-.016):
        for z in (-D,D-.016): box(p,'metal',(x,foot,z),(x+.016,rim,z+.016))
    box(p,'metal',(-W,rim-.012,D-.016),(W,rim,D)); 
    for x in (-W,W-.016): box(p,'metal',(x,rim-.012,-D+.016),(x+.016,rim,D-.016))
    box(p,'metal',(-W,foot,-D),(W,rim,-D+.004)); tiles(p,'blue',(W-.016,foot,-D+.005),(-(2*W-.032),0,0),(0,rim-foot,0),.8) # behind the fish
    tiles(p,'gravel',(-W+e,foot+.018,-D+.005),(2*W-2*e,0,0),(0,0,2*D-.005-e),.24)
    for a,b,q in (((W-e,foot,D-e),(-(2*W-2*e),0,0),0),((-W+e,foot,D-e),(0,0,-(2*D-e-.005)),0),((W-e,foot,-D+.005),(0,0,2*D-e-.005),0)): tiles(p,'gravel',a,b,(0,.018,0),.24)
    for k,(x,z,r) in enumerate(((-.2,-.1,.045),(-.13,-.06,.028),(.22,-.12,.038),(.28,.05,.022),(.02,.1,.018))): rock(p,(x,foot+.016,z),r,k)
    gz,gx=D-.004,W-.004 # glass on three sides, water inside
    sheet(g,'glass',(gx,foot,gz),(gx,rim-.012,gz),(-gx,rim-.012,gz),(-gx,foot,gz)); sheet(g,'glass',(-gx,foot,gz),(-gx,rim-.012,gz),(-gx,rim-.012,-D+.005),(-gx,foot,-D+.005)); sheet(g,'glass',(gx,foot,-D+.005),(gx,rim-.012,-D+.005),(gx,rim-.012,gz),(gx,foot,gz))
    w=rim-.026; sheet(g,'water',(-W+e,w,-D+.005),(-W+e,w,D-e),(W-e,w,D-e),(W-e,w,-D+.005)); sheet(g,'water',(-W+e,w,D-e),(-W+e,w,-D+.005),(W-e,w,-D+.005),(W-e,w,D-e))
    h=rim+.075; r=.012 # the bed on top
    box(p,'white',(-W,rim,-D),(W,h,D),skip='t')
    for a,b in (((-W,-D),(W,-D+r)),((-W,D-r),(W,D)),((-W,-D+r),(-W+r,D-r)),((W-r,-D+r),(W,D-r))): tiles(p,'white',(a[0],h,a[1]),(b[0]-a[0],0,0),(0,0,b[1]-a[1]),.42)
    y=h-.014
    tiles(p,'white',(W-r,y,-D+r),(-(2*W-2*r),0,0),(0,h-y,0),.42); tiles(p,'white',(-W+r,y,D-r),(2*W-2*r,0,0),(0,h-y,0),.42); tiles(p,'white',(-W+r,y,-D+r),(0,0,2*D-2*r),(0,h-y,0),.42); tiles(p,'white',(W-r,y,D-r),(0,0,-(2*D-2*r)),(0,h-y,0),.42)
    tiles(p,'clay',(-W+r,y,-D+r),(2*W-2*r,0,0),(0,0,2*D-2*r),.2)
    tube(p,'pipe',(-.3,foot+.018,-.17),(-.3,rim,-.17),.011); tube(p,'pipe',(-.3,y,-.17),(-.3,h+.05,-.17),.011); tube(p,'pipe',(-.311,h+.05,-.17),(-.2,h+.05,-.17),.011); tube(p,'pipe',(-.211,h+.05,-.17),(-.211,h+.022,-.17),.0109); box(p,'rubber',(-.335,foot+.016,-.195),(-.265,foot+.055,-.135)) # up from the pump
    tube(p,'pipe',(.3,rim-.05,-.16),(.3,rim,-.16),.014) # and back down
    box(p,'metal',(W-.16,rim+.012,D),(W-.05,rim+.066,D+.006),skip='b'); quad(p,'panel',(W-.055,rim+.015,D+.0065),(W-.055,rim+.063,D+.0065),(W-.155,rim+.063,D+.0065),(W-.155,rim+.015,D+.0065))
    lamp(p,l,h,.62); return [p,l,g]
# ---- closed cabinets ----
def plate(p,name,x0,y0,x1,y1,z,holes,size=.36): # a flat front with holes in it
    xs=sorted({x0,x1,*[h[0] for h in holes],*[h[2] for h in holes]}); ys=sorted({y0,y1,*[h[1] for h in holes],*[h[3] for h in holes]})
    for a,b in zip(xs,xs[1:]):
        for c,d in zip(ys,ys[1:]):
            if not any(h[0]-1e-6<=a and b<=h[2]+1e-6 and h[1]-1e-6<=c and d<=h[3]+1e-6 for h in holes): tiles(p,name,(b,c,z),(a-b,0,0),(0,d-c,0),size)
def cabinet(p,w,h,d,holes,b=.012): # the back on the wall at z=0, its front edges cut off
    x,y=w/2,h/2; f=d-b
    tiles(p,'white',(-x,-y,f),(0,0,-f),(0,h,0),.36); tiles(p,'white',(x,-y,0),(0,0,f),(0,h,0),.36); tiles(p,'white',(-x,y,0),(w,0,0),(0,0,f),.36); tiles(p,'white',(-x,-y,f),(w,0,0),(0,0,-f),.36); tiles(p,'white',(-x,-y,0),(w,0,0),(0,h,0),.36)
    quad(p,'white',(x,-y,f),(x,y,f),(x-b,y-b,d),(x-b,-y+b,d),.05); quad(p,'white',(-x+b,-y+b,d),(-x+b,y-b,d),(-x,y,f),(-x,-y,f),.05)
    p.face([(x,y,f),(-x,y,f),(-x+b,y-b,d),(x-b,y-b,d)],[cell('white',0,0),cell('white',1,0),cell('white',1,.05),cell('white',0,.05)]); p.face([(-x,-y,f),(x,-y,f),(x-b,-y+b,d),(-x+b,-y+b,d)],[cell('white',0,0),cell('white',1,0),cell('white',1,.05),cell('white',0,.05)])
    plate(p,'white',-x+b,-y+b,x-b,y-b,d,holes)
    for s in (-1,1): # something to hold on to when there's no up
        k=s*(x+.024); tube(p,'rail',(k,-y*.62,d*.62),(k,y*.62,d*.62),.009,10)
        for e in (-y*.62,y*.62): box(p,'metal',(min(s*x,k+s*.009),e-.013,d*.62-.013),(max(s*x,k+s*.009),e+.013,d*.62+.013))
def chamber(p,name,hole,z0,z1,skip=''): # the walls behind a window
    x0,y0,x1,y1=hole
    tiles(p,name,(x1,y0,z0),(x0-x1,0,0),(0,y1-y0,0),.7); tiles(p,name,(x0,y0,z0),(0,0,z1-z0),(0,y1-y0,0),.7); tiles(p,name,(x1,y0,z1),(0,0,z0-z1),(0,y1-y0,0),.7)
    if 'd' not in skip: tiles(p,name,(x0,y0,z0),(x1-x0,0,0),(0,0,z1-z0),.7)
    if 't' not in skip: tiles(p,name,(x0,y1,z1),(x1-x0,0,0),(0,0,z0-z1),.7)
def pane(p,g,kind,hole,z): # glass in a dark frame, with two latches
    x0,y0,x1,y1=hole; e=.01
    sheet(g,kind,(x1,y0,z),(x1,y1,z),(x0,y1,z),(x0,y0,z))
    for lo,hi in (((x0-e,y0-e),(x1+e,y0)),((x0-e,y1),(x1+e,y1+e)),((x0-e,y0),(x0,y1)),((x1,y0),(x1+e,y1))): box(p,'metal',(lo[0],lo[1],z-.004),(hi[0],hi[1],z+.005),skip='b')
    for k in (.25,.75): x=x0+(x1-x0)*k; box(p,'pipe',(x-.014,y1+.001,z),(x+.014,y1+.02,z+.011),skip='b')
def pillow(p,x,y,z,w,d,h): # a bag with roots in it
    a=[(x-w/2,y,z-d/2),(x-w/2,y,z+d/2),(x+w/2,y,z+d/2),(x+w/2,y,z-d/2)]; i=.24; t=[(x-w/2*(1-i),y+h,z-d/2*(1-i)),(x-w/2*(1-i),y+h,z+d/2*(1-i)),(x+w/2*(1-i),y+h,z+d/2*(1-i)),(x+w/2*(1-i),y+h,z-d/2*(1-i))]
    p.face([t[3],t[2],t[1],t[0]][::-1],[cell('bag',0,1),cell('bag',0,0),cell('bag',1,0),cell('bag',1,1)])
    for j in range(4): k=(j+1)%4; p.face([a[j],a[k],t[k],t[j]],[cell('bag',0,0),cell('bag',1,0),cell('bag',1,.3),cell('bag',0,.3)])
def screen(p,x,y,z,w=.09,h=.056): box(p,'metal',(x-w/2,y-h/2,z),(x+w/2,y+h/2,z+.007),skip='b'); quad(p,'panel',(x+w/2-.004,y-h/2+.004,z+.0075),(x+w/2-.004,y+h/2-.004,z+.0075),(x-w/2+.004,y+h/2-.004,z+.0075),(x-w/2+.004,y-h/2+.004,z+.0075))
def label(p,x,y,z,w=.05,h=.05): quad(p,'label',(x+w/2,y-h/2,z+.001),(x+w/2,y+h/2,z+.001),(x-w/2,y+h/2,z+.001),(x-w/2,y-h/2,z+.001))
def wallgarden():
    p,l,g=Part('wall garden',0),Part('wall garden lamp',1),Part('wall garden glass',2); w,h,d=.56,.42,.22; o=(-.235,-.115,.235,.16)
    cabinet(p,w,h,d,[o]); chamber(p,'grow',o,.014,d); pane(p,g,'glass',o,d)
    tiles(l,'lamp',(-.2,o[3]-.003,.19),(.4,0,0),(0,0,-.15),.4) # the light
    for x in (-.155,0,.155): pillow(p,x,o[1],.1,.13,.13,.034)
    screen(p,.17,-.16,d); label(p,-.19,-.16,d); tube(p,'pipe',(-.12,-.16,d-.002),(-.12,-.16,d+.012),.017,14); tube(p,'rail',(-.12,-.16,d+.012),(-.12,-.16,d+.016),.01,12) # where the water goes in
    return [p,l,g]
def wallaquaponics():
    p,l,g=Part('wall aquaponics',0),Part('wall aquaponics lamp',1),Part('wall aquaponics glass',2); w,h,d=.56,.52,.23; t=(-.235,-.165,.235,.045); o=(-.235,.09,.235,.235)
    cabinet(p,w,h,d,[t,o]); chamber(p,'blue',t,.014,d,skip='d'); pane(p,g,'water',t,d); chamber(p,'grow',o,.014,d); pane(p,g,'glass',o,d)
    tiles(p,'gravel',(t[0],t[1]+.012,.014),(t[2]-t[0],0,0),(0,0,d-.014),.24); tiles(p,'gravel',(t[2],t[1],d-.006),(t[0]-t[2],0,0),(0,.012,0),.24)
    rock(p,(-.15,t[1]+.01,.07),.035,3); rock(p,(-.1,t[1]+.01,.1),.022,8); rock(p,(.14,t[1]+.01,.06),.028,5)
    tiles(l,'lamp',(-.2,o[3]-.003,.19),(.4,0,0),(0,0,-.15),.4); tiles(l,'lamp',(-.17,t[3]-.002,.15),(.34,0,0),(0,0,-.07),.4)
    for x in (-.17,-.057,.057,.17): pillow(p,x,o[1],.1,.1,.12,.022)
    screen(p,.17,-.21,d); label(p,-.19,-.21,d); tube(p,'pipe',(-.262,-.1,d),(-.262,.15,d),.007,8); tube(p,'pipe',(.262,-.1,d),(.262,.15,d),.007,8)
    return [p,l,g]
def walllab(): # the instruments themselves are Near Future's, see Equipment.cfg
    p=Part('wall lab',0); w,h,d=.72,.52,.215; holes=[(-.345,-.232,-.011,-.004),(.011,-.232,.345,-.004),(-.345,.004,-.011,.232),(.011,.004,.345,.232)]
    cabinet(p,w,h,d,holes)
    for o in holes: chamber(p,'metal',o,.012,d)
    label(p,0,.2465,d,.02,.02); return [p]
# ---- the workshop ----
def turn(p,name,a,d,prof,sides=16,inside=False): # turned on a lathe: prof is a list of (how far along d, radius)
    l=math.sqrt(sum(x*x for x in d)); d=[x/l for x in d]; up=(0,1,0) if abs(d[1])<.9 else (1,0,0)
    x=[up[1]*d[2]-up[2]*d[1],up[2]*d[0]-up[0]*d[2],up[0]*d[1]-up[1]*d[0]]; m=math.sqrt(sum(k*k for k in x)); x=[k/m for k in x]; y=[d[1]*x[2]-d[2]*x[1],d[2]*x[0]-d[0]*x[2],d[0]*x[1]-d[1]*x[0]]
    ring=[[x[k]*math.cos(2*math.pi*j/sides)+y[k]*math.sin(2*math.pi*j/sides) for k in range(3)] for j in range(sides)]
    P=lambda q,n: tuple(a[k]+d[k]*q[0]+n[k]*q[1] for k in range(3)); far=max(q[0] for q in prof)-min(q[0] for q in prof) or 1
    for q,r in zip(prof,prof[1:]):
        dt,dr=r[0]-q[0],r[1]-q[1]; h=math.sqrt(dt*dt+dr*dr) or 1; N=lambda n: tuple((n[k]*dt-d[k]*dr)/h*(-1 if inside else 1) for k in range(3))
        for j in range(sides):
            k=(j+1)%sides; n0,n1=ring[j],ring[k]; v0,v1=(q[0]-prof[0][0])/far%1.0001,(r[0]-prof[0][0])/far%1.0001
            pts=[P(q,n0),P(q,n1),P(r,n1),P(r,n0)]; uv=[cell(name,j/sides,v0),cell(name,(j+1)/sides,v0),cell(name,(j+1)/sides,v1),cell(name,j/sides,v1)]; ns=[N(n0),N(n1),N(n1),N(n0)]
            if inside: pts,uv,ns=pts[::-1],uv[::-1],ns[::-1]
            if q[1]<1e-6: pts,uv,ns=(pts[1:],uv[1:],ns[1:]) if not inside else (pts[:3],uv[:3],ns[:3])
            elif r[1]<1e-6: pts,uv,ns=(pts[:3],uv[:3],ns[:3]) if not inside else (pts[1:],uv[1:],ns[1:])
            p.face(pts,uv,ns)
def slab(p,name,out,z0,z1,at=(0,0),turned=0,size=.12): # a flat shape cut out of plate, lying against the wall. out goes round against the clock, with x to the right in the drawing.
    c,s_=math.cos(math.radians(turned)),math.sin(math.radians(turned)); out=[(at[0]-(x*c-y*s_),at[1]+x*s_+y*c) for x,y in out][::-1]
    left=list(range(len(out))); cr=lambda a,b,c: (b[0]-a[0])*(c[1]-a[1])-(b[1]-a[1])*(c[0]-a[0]); uv=lambda q: cell(name,min(1,max(0,.5+(q[0]-at[0])/size)),min(1,max(0,.5+(q[1]-at[1])/size)))
    tris=[]
    while len(left)>3:
        for i in range(len(left)):
            a,b,c_=[out[left[(i+k)%len(left)]] for k in (-1,0,1)]
            if cr(a,b,c_)<=1e-12: continue
            if any(cr(a,b,q)>=0 and cr(b,c_,q)>=0 and cr(c_,a,q)>=0 for q in (out[k] for k in left) if q not in (a,b,c_)): continue
            tris.append((a,b,c_)); left.pop(i); break
        else: raise Exception('bad outline')
    tris.append(tuple(out[k] for k in left))
    for t in tris: p.face([(x,y,z1) for x,y in t],[uv(q) for q in t])
    for a,b in zip(out,out[1:]+out[:1]): p.face([(a[0],a[1],z1),(a[0],a[1],z0),(b[0],b[1],z0),(b[0],b[1],z1)],[uv(a),uv(a),uv(b),uv(b)])
def strip(p,name,x0,x1,y0,y1,z,size): # like tiles, but whole ones from the left, for patterns that have to line up
    x=x1
    while x>x0+1e-6:
        y=y0; a=min(size,x-x0)
        while y<y1-1e-6: b=min(size,y1-y); quad(p,name,(x,y,z),(x,y+b,z),(x-a,y+b,z),(x-a,y,z),a/size,b/size); y+=b
        x-=a
def arc(x,y,r,a,b,n=8): return [(x+r*math.cos(math.radians(a+(b-a)*k/n)),y+r*math.sin(math.radians(a+(b-a)*k/n))) for k in range(n+1)]
def wrench(l,w): # open at the top, a ring at the bottom
    r=w*1.15; return [(w*.42,r*.9),(w*.42,l-r*1.1)]+arc(0,l,r*1.12,-60,62,6)+[(w*.52,l+r*.9),(w*.5,l+r*.05),(-w*.5,l+r*.05),(-w*.52,l+r*.9)]+arc(0,l,r*1.12,118,240,6)+[(-w*.42,l-r*1.1),(-w*.42,r*.9)]+arc(0,0,r,115,425,14)
def tools(p,x,y,z,few=False): # hanging on the board, x to the right as you look at it
    X=lambda k: -(x+k)
    for k,l,w in ((0,.105,.013),(.036,.088,.011),(.068,.072,.009)): slab(p,'pipe',wrench(l,w),z,z+.006,(X(k),y))
    k=.118 # hammer
    tube(p,'wood',(X(k),y-.005,z+.008),(X(k),y+.105,z+.008),.0065,8); box(p,'metal',(X(k)-.019,y+.1,z),(X(k)+.012,y+.122,z+.018)); turn(p,'pipe',(X(k)-.019,y+.111,z+.009),(-1,0,0),[(0,.008),(.008,.011),(.014,.011),(.014,0)],10); slab(p,'pipe',[(0,-.009),(.026,-.002),(.026,.002),(0,.009)],z+.005,z+.013,(X(k)+.011-.0,y+.111),180)
    for j,(k,c) in enumerate(((.163,'red'),(.186,'hazard'),(.209,'rail'))): # screwdrivers
        turn(p,'red' if c=='hazard' else c,(X(k),y+.118,z+.009),(0,-1,0),[(0,0),(0,.0065),(.006,.0085),(.03,.0085),(.036,.006),(.04,.006)],10); tube(p,'pipe',(X(k),y+.08,z+.009),(X(k),y+.03-.012*j,z+.009),.0026,6)
        box(p,'metal',(X(k)-.011,y+.086,z),(X(k)+.011,y+.09,z+.02))
    if few: return
    slab(p,'pipe',[(0,0),(.15,0),(.15,.012),(.0,.036)],z,z+.0025,(X(.02),y-.062),0,.2); slab(p,'wood',[(-.045,-.006),(.004,-.004),(.004,.04),(-.03,.046),(-.045,.03)],z,z+.012,(X(.02),y-.062)) # saw
def bell(p,a,d,h,r,name='pipe'): # a small rocket engine
    q=[(0,r*.3),(h*.22,r*.3),(h*.3,r*.2),(h*.45,r*.42),(h*.7,r*.74),(h,r)]; turn(p,name,a,d,q,18); turn(p,'metal',a,d,[(t+.0005,max(.001,k-.0012)) for t,k in q[2:]],18,True); turn(p,'metal',a,d,[(h*.02,0),(h*.02,r*.45),(h*.1,r*.45),(h*.1,r*.3)],18)
    turn(p,name,a,d,[(h*.985,r*1.0),(h*.985,r*1.04),(h*1.0,r*1.04),(h*1.0,r*.985)],18)
def lathe(p,x,y,z): # 26 cm, its chuck to the right
    box(p,'metal',(x-.13,y,z-.04),(x+.13,y+.014,z+.045)); box(p,'steel',(x-.125,y+.014,z-.02),(x+.06,y+.034,z-.008)); box(p,'steel',(x-.125,y+.014,z+.01),(x+.06,y+.034,z+.022))
    box(p,'white',(x+.055,y+.014,z-.036),(x+.13,y+.108,z+.036)); box(p,'rail',(x+.06,y+.108,z-.031),(x+.125,y+.113,z+.031)); quad(p,'panel',(x+.122,y+.03,z+.0365),(x+.122,y+.072,z+.0365),(x+.064,y+.072,z+.0365),(x+.064,y+.03,z+.0365)); tube(p,'red',(x+.078,y+.09,z+.036),(x+.078,y+.09,z+.044),.008,12)
    c=y+.074; turn(p,'pipe',(x+.055,c,z),(-1,0,0),[(0,.02),(.006,.032),(.026,.032),(.028,.03),(.028,.012)],18)
    for a in (90,210,330): dy,dz=math.sin(math.radians(a)),math.cos(math.radians(a)); box(p,'metal',(x+.016,c+dy*.02-.006,z+dz*.02-.006),(x+.028,c+dy*.02+.006,z+dz*.02+.006)) # jaws
    bell(p,(x+.02,c,z),(-1,0,0),.07,.03); turn(p,'pipe',(x-.075,c,z),(1,0,0),[(0,.009),(.012,.009),(.026,.001)],10) # what's being made, and what holds its other end
    box(p,'white',(x-.12,y+.034,z-.02),(x-.075,c+.014,z+.02)); tube(p,'pipe',(x-.12,c,z),(x-.135,c,z),.004,8); turn(p,'rail',(x-.133,c,z),(-1,0,0),[(0,.0),(0,.018),(.006,.018),(.006,0)],14)
    box(p,'rail',(x-.04,y+.034,z-.01),(x+.0,y+.044,z+.05)); box(p,'metal',(x-.03,y+.044,z+.03),(x-.012,c-.004,z+.044)); box(p,'pipe',(x-.024,c-.008,z+.024),(x-.018,c-.002,z+.044)) # the cutter
    turn(p,'metal',(x-.02,y+.024,z+.05),(0,0,1),[(0,.0),(0,.013),(.005,.013),(.005,0)],14)
def vise(p,x,y,z):
    turn(p,'metal',(x,y,z),(0,1,0),[(0,.034),(.008,.034),(.012,.024),(.024,.022)],16); box(p,'rail',(x-.02,y+.022,z-.04),(x+.02,y+.044,z+.03)); box(p,'rail',(x-.032,y+.03,z-.018),(x+.032,y+.078,z+.0)); box(p,'pipe',(x-.032,y+.056,z+.0),(x+.032,y+.078,z+.004)); box(p,'pipe',(x-.032,y+.056,z+.02),(x+.032,y+.078,z+.024)); box(p,'rail',(x-.032,y+.03,z+.024),(x+.032,y+.078,z+.042))
    tube(p,'pipe',(x,y+.042,z+.042),(x,y+.042,z+.078),.006,10); tube(p,'pipe',(x-.036,y+.05,z+.072),(x+.034,y+.034,z+.072),.0032,8); turn(p,'metal',(x-.036,y+.05,z+.072),(-1,.2,0),[(-.003,0),(-.003,.0055),(.003,.0055),(.003,0)],8); turn(p,'metal',(x+.034,y+.034,z+.072),(1,-.2,0),[(-.003,0),(-.003,.0055),(.003,.0055),(.003,0)],8)
    box(p,'steel',(x-.02,y+.05,z+.004),(x+.02,y+.11,z+.02)) # a piece of metal in it
def desk():
    use('shop'); p,l=Part('workshop desk',0),Part('workshop desk light',1); w,d,t=.42,.21,.31
    box(p,'wood',(-w,t-.026,-d),(w,t,d),size=.4); box(p,'steel',(-w-.003,t-.029,d),(w+.003,t+.002,d+.005))
    for s in (-1,1): box(p,'steel',(min(s*w,s*(w+.003)),t-.029,-d),(max(s*w,s*(w+.003)),t+.002,d))
    # drawers, on the left as you look at it
    a,b=.14,.41; box(p,'red',(a,.022,-d+.01),(b,t-.026,d-.018),skip='t'); box(p,'rubber',(a+.01,0,-d+.02),(b-.01,.022,d-.03))
    y=.03
    for h in (.078,.062,.05,.05):
        box(p,'red',(a+.008,y,d-.018),(b-.008,y+h-.005,d-.008),skip='b'); m=y+h-.02
        box(p,'pipe',(a+.05,m,d-.008),(b-.05,m+.008,d+.004),skip='b'); box(p,'white',(b-.045,m-.012 if h>.055 else m-.008,d-.008),(b-.02,m+.006,d-.0072),skip='b'); y+=h
    # a shelf for what's been made
    for z in (-d+.01,d-.03): box(p,'metal',(-.41,0,z),(-.388,t-.026,z+.022))
    box(p,'metal',(-.388,t-.05,d-.03),(a,t-.026,d-.012)); box(p,'steel',(-.41,.05,-d+.01),(a,.06,d-.008)); box(p,'metal',(-.41,.044,d-.012),(a,.06,d-.006)); box(p,'steel',(-.388,.06,-d+.01),(a,t-.026,-d+.014),size=.3); box(p,'metal',(a-.022,0,d-.03),(a,.05,d-.008))
    for k in range(5): tube(p,'pipe' if k%2 else 'steel',(-.375,.07+(.0175 if k>2 else 0),-.16+(k%3)*.02+(.01 if k>2 else 0)),(.11,.07+(.0175 if k>2 else 0),-.16+(k%3)*.02+(.01 if k>2 else 0)),.0095,8) # bars
    turn(p,'white',(-.3,.06,.05),(0,1,0),[(0,.03),(0,.05),(.02,.055),(.1,.055),(.12,.045),(.13,.02),(.13,0)],20); turn(p,'red',(-.3,.06,.05),(0,1,0),[(.045,.0555),(.07,.0555)],20); tube(p,'pipe',(-.3,.19,.05),(-.3,.2,.05),.009,10) # a tank
    bell(p,(-.15,.155,.06),(0,-1,0),.095,.048); bell(p,(-.03,.135,-.02),(0,-1,0),.075,.036,'steel')
    box(p,'red',(.01,.06,.02),(.12,.12,.12)); box(p,'metal',(.005,.12,.015),(.125,.127,.125)); tube(p,'pipe',(.035,.145,.07),(.095,.145,.07),.005,8); tube(p,'pipe',(.035,.125,.07),(.035,.145,.07),.004,6); tube(p,'pipe',(.095,.125,.07),(.095,.145,.07),.004,6) # a toolbox
    # the board
    top=.67; box(p,'white',(-w,t,-d),(w,top,-d+.007),skip='f'); strip(p,'peg',-w,w,t,top,-d+.008,.12)
    for x in (-w,w-.014): box(p,'metal',(x,t,-d-.002),(x+.014,top,-d+.014))
    box(p,'metal',(-w,top-.004,-d-.002),(w,top+.01,-d+.014)); box(p,'white',(-w+.03,top+.01,-d),(w-.03,top+.03,-d+.13)); tiles(l,'lamp',(-w+.05,top+.0095,-d+.12),(2*w-.1,0,0),(0,0,-.085),.4)
    tools(p,-.385,.47,-d+.0085)
    k=.105; quad(p,'print',(-k,.375,-d+.0095),(-k,.645,-d+.0095),(-k-.27,.645,-d+.0095),(-k-.27,.375,-d+.0095)) # the drawing
    for x,y in ((-k-.01,.635),(-k-.26,.635),(-k-.01,.385),(-k-.26,.385)): turn(p,'red',(x,y,-d+.009),(0,0,1),[(0,.007),(.004,.007),(.004,0)],10)
    # on top
    vise(p,.335,t,.13); lathe(p,.03,t,-.06)
    turn(p,'white',(-.35,t,.08),(0,1,0),[(0,.02),(.045,.022),(.045,.0195)],14); turn(p,'white',(-.35,t,.08),(0,1,0),[(.034,.0195),(.045,.0195)],14,True); turn(p,'rubber',(-.35,t,.08),(0,1,0),[(.034,.0198),(.034,0)],14)
    for a in range(5): a0,a1=[math.radians(-80+40*(a+e)) for e in (0,1)]; tube(p,'white',(-.369-.012*math.cos(a0),t+.023+.013*math.sin(a0),.08),(-.369-.012*math.cos(a1),t+.023+.013*math.sin(a1),.08),.0028,6) # a mug
    bell(p,(-.25,t+.062,-.03),(0,-1,0),.062,.034)
    return [p,l]
def wallshop():
    use('shop'); p,l,g=Part('wall workshop',0),Part('wall workshop light',1),Part('wall workshop glass',2); w,h,d=.72,.52,.215; o=(.0,-.165,.325,.205); q=(-.33,-.01,-.03,.23)
    cabinet(p,w,h,d,[o,q]); chamber(p,'steel',o,.012,d); pane(p,g,'glass',o,d); chamber(p,'metal',q,.175,d); strip(p,'peg',q[0],q[2],q[1],q[3],.176,.12)
    tiles(l,'lamp',(o[0]+.03,o[3]-.003,.19),(o[2]-o[0]-.06,0,0),(0,0,-.1),.4)
    # the machine that makes parts, closed so that nothing floats away
    mx=(o[0]+o[2])/2; y0=o[1]
    box(p,'metal',(mx-.1,y0,.03),(mx+.1,y0+.022,.185)); box(p,'rail',(mx-.085,y0+.022,.045),(mx+.085,y0+.03,.17)); bell(p,(mx,y0+.128,.11),(0,-1,0),.098,.05)
    for x in (o[0]+.018,o[2]-.018): tube(p,'pipe',(x,y0,.06),(x,o[3],.06),.007,10); box(p,'rail',(x-.014,y0+.205,.045),(x+.014,y0+.24,.085))
    for z in (.055,.075): tube(p,'pipe',(o[0]+.018,y0+.222,z),(o[2]-.018,y0+.222,z),.005,8)
    box(p,'white',(mx-.035,y0+.185,.045),(mx+.035,y0+.262,.135)); box(p,'red',(mx-.035,y0+.24,.1355),(mx+.035,y0+.25,.1365),skip='b'); turn(p,'pipe',(mx,y0+.185,.11),(0,-1,0),[(0,.018),(.018,.018),(.038,.006),(.052,.004),(.052,0)],12)
    strip(p,'hazard',o[0]-.008,o[2]-.1,o[1]-.046,o[1]-.022,d+.001,.048); screen(p,o[2]-.04,o[1]-.045,d,.08,.05)
    # tools under straps
    tools(p,.066,.07,.1765,True)
    for y in (.092,.165): box(p,'rubber',(q[0],y,.1985),(q[2],y+.011,.2015))
    for y in (.092,.165):
        for x in (q[0]+.006,q[2]-.006): turn(p,'pipe',(x,y+.0055,.2015),(0,0,1),[(0,.005),(.003,.005),(.003,0)],8)
    # the screen, and two drawers that click shut
    x0,x1,y0,y1=-.322,-.142,-.215,-.035; box(p,'metal',(x0-.006,y0-.006,d),(x1+.006,y1+.006,d+.01),skip='b'); quad(l,'print',(x1,y0,d+.0105),(x1,y1,d+.0105),(x0,y1,d+.0105),(x0,y0,d+.0105))
    for y in (-.215,-.12): box(p,'red',(-.128,y,d),(-.03,y+.085,d+.01),skip='b'); box(p,'pipe',(-.105,y+.056,d+.01),(-.053,y+.064,d+.022),skip='b'); box(p,'metal',(-.09,y+.012,d+.01),(-.068,y+.03,d+.014),skip='b')
    return [p,l,g]
if __name__=='__main__':
    write(sys.argv[1]+'/fbi-desk.mu','fbi-desk',desk(),'shop'); write(sys.argv[1]+'/fbi-wall-workshop.mu','fbi-wall-workshop',wallshop(),'shop'); use('green')
    write(sys.argv[1]+'/fbi-garden.mu','fbi-garden',garden()); w,d,h=BED; write(sys.argv[1]+'/fbi-garden-bed.mu','fbi-garden-bed',gardenbed(),solid=((2*w,h,2*d),(0,h/2,0))); write(sys.argv[1]+'/fbi-aquaponics.mu','fbi-aquaponics',aquaponics())
    write(sys.argv[1]+'/fbi-wall-garden.mu','fbi-wall-garden',wallgarden()); write(sys.argv[1]+'/fbi-wall-aquaponics.mu','fbi-wall-aquaponics',wallaquaponics()); write(sys.argv[1]+'/fbi-wall-lab.mu','fbi-wall-lab',walllab())

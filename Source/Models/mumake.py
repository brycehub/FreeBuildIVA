#!/usr/bin/env python3
# mumake.py <folder> : writes the models that Equipment.cfg uses: the planter, the fish tank, and three closed cabinets for on a wall. Plain boxes, tubes and flat faces.
# Unity axes: x right, y up, z to the front. Origin in the middle of the footprint, on the floor. For the cabinets: in the middle of the back, on the wall.
import struct, sys, math
CELLS={n:(i%4,i//4) for i,n in enumerate(['wood','soil','gravel','clay','metal','white','pipe','blue','lamp','panel','rock','rubber','grow','rail','bag','label'])}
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
    cx,cy=CELLS[name]; e=.02; u=e+u*(1-2*e); v=e+v*(1-2*e); return ((cx+u)/4,1-(cy+1-v)/4)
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
MATS=[('fbi green','KSP/Specular',0),('fbi light','KSP/Unlit',0),('fbi glass','KSP/Alpha/Translucent Specular',1)]
def write(path,name,parts):
    def node(n,body): return s(n)+f(0,0,0, 0,0,0,1, 1,1,1)+body
    def mesh(p):
        b=i(13,len(p.v),1)+i(14)+b''.join(f(*v) for v in p.v)+i(15)+b''.join(f(*u) for u in p.u)+i(17)+b''.join(f(*n) for n in p.n)
        tan=[]
        for n in p.n: t=(n[2],0,-n[0]) if abs(n[1])<.9 else (1,0,0); l=math.sqrt(sum(x*x for x in t)) or 1; tan.append((t[0]/l,t[1]/l,t[2]/l,-1))
        return b+i(18)+b''.join(f(*t) for t in tan)+i(19,len(p.t))+i(*p.t)+i(22)
    body=b''
    for p in parts: body+=i(0)+node(p.name,i(24)+s('Untagged')+i(0)+i(7)+mesh(p)+i(8)+bytes([1,1])+i(1,p.mat)+i(1))
    mats=[MATS[k] for k in range(max(p.mat for p in parts)+1)] # KSP trips over materials that nothing uses
    m=i(10,len(mats))
    for n,sh,tex in mats:
        props=[('_MainTex',4,i(tex)+f(1,1,0,0))]
        if sh!='KSP/Unlit': props+=[('_SpecColor',0,f(.5,.5,.5,1) if tex else f(.18,.18,.18,1)),('_Shininess',3,f(.6 if tex else .25))]
        if tex: props+=[('_Color',0,f(1,1,1,1)),('_Opacity',3,f(1))]
        elif sh=='KSP/Unlit': props+=[('_Color',0,f(1,1,1,1))]
        m+=s(n)+s(sh)+i(len(props))+b''.join(s(a)+i(t)+b for a,t,b in props)
    names=['fbi-green.png','fbi-green-glass.png'][:max(tex for n,sh,tex in mats)+1]; t=i(12,len(names))+b''.join(s(n)+i(0) for n in names)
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
if __name__=='__main__':
    write(sys.argv[1]+'/fbi-garden.mu','fbi-garden',garden()); write(sys.argv[1]+'/fbi-aquaponics.mu','fbi-aquaponics',aquaponics())
    write(sys.argv[1]+'/fbi-wall-garden.mu','fbi-wall-garden',wallgarden()); write(sys.argv[1]+'/fbi-wall-aquaponics.mu','fbi-wall-aquaponics',wallaquaponics()); write(sys.argv[1]+'/fbi-wall-lab.mu','fbi-wall-lab',walllab())

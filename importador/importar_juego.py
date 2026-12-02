#!/usr/bin/env python3
"""Convierte la respuesta `sheet` del juego en un archivo de personaje de la app (guildlands-personaje-1).
Uso: python importar_juego.py sheet.json [salida.json] [--mazmorras N]
Solo lee el JSON de `sheet` (sin tokens ni cookies). Los bonos con tier (T1..T5) no vienen en `sheet`: se importan sin tier."""
import json,sys,os
D=os.path.dirname(os.path.abspath(__file__))
defs={d['id']:d for d in json.load(open(os.path.join(D,'defs.json'),encoding='utf-8'))}
N=json.load(open(os.path.join(D,'nombres_es.json'),encoding='utf-8'))
RAR={'common':'Común','uncommon':'Poco común','rare':'Raro','epic':'Épico','legendary':'Legendario'}
TIPO={'helm':'Casco','weapon':'Arma','shield':'Escudo','ring1':'Anillo','amulet':'Amuleto','chest':'Torso','cape':'Capa'}
ARMA={'sword':'Espada','axe':'Hacha','dagger':'Daga','bow':'Arco','crossbow':'Ballesta','staff':'Bastón','wand':'Vara','claw':'Garra','flask':'Frasco','arrow':'Flechas'}
ORDEN=['strength','agility','intelligence','charisma','stamina']
def fmt(k,v):
    s=('%g'%v); return ('+'+s if v>=0 else s)+('%' if k.endswith('Pct') else '')

P=json.load(open(os.path.join(D,'pools.json'),encoding='utf-8'))
def calcular_mods(d,e):
    """Réplica de Xf/ISe del juego: base + mods del set. rolledMods = TIER (1..3) de cada stat, no valor."""
    mods=dict(d['baseMods']); tier={}; rolled=e.get('rolledMods') or {}
    if d.get('set'):
        if d.get('modPool'):
            pool=d['modPool'] if not rolled else [next((n for n in d['modPool'] if n in rolled),d['modPool'][0])]
        else: pool=P['xT'].get(d['set'].split('_')[0] if d['set'] not in P['xT'] else d['set'],[])[:P['o6'].get(e['rarity'],1)]
        for st in pool:
            t=min(max(int(rolled.get(st,1)),1),3); tier[st]=t
            mods[st]=mods.get(st,0)+P['tiers'][st][t-1]
    if e.get('excellent'):
        for k,v in list(mods.items()):
            if v>0: mods[k]=-(-v*(1+P['Kfe'])//1)
    return mods,tier

ATLAS={'helm':'helm','weapon':'weapon','shield':'shield','chest':'armor'}
def arte(d,raza):
    """icono 'helm27' -> celda del atlas (16 columnas de 32 px). Cotejado con 4 iconos de GRAN BARBA; torso usa spriteByRace."""
    import re
    a=ATLAS.get(d['slot'])
    if not a: return None
    n=(d.get('spriteByRace') or {}).get(raza) or d.get('icon') or ''
    m=re.search(r'(\d+)',n)
    if not m: return None
    i=int(m.group(1)); return {'a':a,'c':i%16,'r':i//16}
def main():
    a=[x for x in sys.argv[1:] if not x.startswith('--')]; maz=5
    if '--mazmorras' in sys.argv: maz=int(sys.argv[sys.argv.index('--mazmorras')+1]); a=[x for x in a if x!=str(maz)]
    sh=json.load(open(a[0],encoding='utf-8')); lvl=sh['level']
    eq={k:None for k in ['helm','weapon','shield','chest','ring1','ring2','amulet','cape']}
    for e in sh.get('equipped',[]):
        d=defs.get(e['defId'])
        if not d: print('defId desconocido',e['defId'],file=sys.stderr); continue
        slot=d['slot']
        if slot=='none': continue   # pociones, monturas, bolsas, munición
        if slot=='ring1' and eq['ring1'] is not None: slot='ring2'
        if slot not in eq: print('slot no soportado',slot,file=sys.stderr); continue
        mods,tier=calcular_mods(d,e)
        nom=N['noun'].get('weapon.'+d['weaponType'] if d.get('weaponType') else d['slot'],TIPO[d['slot']])
        if d.get('set'): nom+=' de '+N['set'].get(d['set'].rsplit('_',1)[0] if d['set'] not in N['set'] else d['set'],d['set'])
        it={'nombre':nom,'tipo':TIPO[d['slot']],'rareza':RAR.get(e['rarity'],'Común'),'nivel':d.get('minLevel',1),
            'mods':[[N['mod'].get(k,k),fmt(k,v),('T%d'%tier[k]) if k in tier else ''] for k,v in mods.items() if v]}
        ar=arte(d,sh['race'])
        if ar: it['art']=ar
        if d.get('weaponType'): it['tipoArma']=ARMA.get(d['weaponType'],d['weaponType'])
        if e.get('excellent'): it['nota']='Excelente'
        eq[slot]=it
    eq['otros']={'mods':[]}
    # reparto = atributos del juego − base de clase/raza (la app lo deduce si no se conoce: aquí se deja a [0..] y se avisa)
    pj={'formato':'guildlands-personaje-1','nombre':sh['name'],'raza':sh['race'],'clase':sh['class'],'nivel':lvl,'mazmorras':maz,
        'reparto':None,'atributos_juego':[sh[k] for k in ORDEN],'puntos_sin_gastar':sh.get('unspentPoints',0),'equipo':eq}
    out=a[1] if len(a)>1 else os.path.splitext(a[0])[0]+'_pj.json'
    json.dump(pj,open(out,'w',encoding='utf-8'),ensure_ascii=False,indent=1); print('OK ->',out)
main()

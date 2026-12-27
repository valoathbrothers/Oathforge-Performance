"""Run the trusted tester proof under the installed Unity Mono runtime, offline.

Only the proof executable is entered. There is no game window, hooked process,
network access, plugin initialization, or loading a player or world.
"""
from ctypes import c_char_p as text, c_int, c_void_p as ptr, CDLL, POINTER
from hashlib import sha256
from pathlib import Path
import argparse,sys,os
base=Path(__file__).resolve().parents[1]
def accepted(path,key=None):
    if path.resolve()!=path or not path.is_file():raise RuntimeError('Expected a fixed local input')
    if key and sha256(path.read_bytes()).hexdigest().upper()!=key:raise RuntimeError('Recheck input '+path.name)
    return path
def main():
    a=argparse.ArgumentParser()
    a.add_argument('version',choices=('2.0.0','2.0.1'))
    a.add_argument('--runner',type=Path,default=base/'build'/'RebuildTests.exe')
    probe=a.add_mutually_exclusive_group()
    probe.add_argument('--synthetic',choices=('good','alias','mixed'))
    probe.add_argument('--costs',action='store_true')
    a.add_argument('--core',type=Path,required=True)
    a.add_argument('--game',type=Path,default=Path(os.environ['ProgramFiles(x86)'])/'Steam/steamapps/common/Valheim')
    a.add_argument('--cache',type=Path,default=Path(os.environ['APPDATA'])/'Thunderstore Mod Manager/DataFolder/Valheim/cache')
    opts=a.parse_args()
    v=opts.version
    core=opts.core.absolute()
    root=core.parent
    managed=opts.game.absolute()/'valheim_Data'/'Managed'
    runtime=opts.game.absolute()/'MonoBleedingEdge'
    runner=accepted(opts.runner.absolute())
    cache=opts.cache.absolute()
    old=v=='2.0.0'
    trader=accepted(cache/'shudnal-TradersExtended'/'2.0.6'/'TradersExtended.dll',
       'C973C480C91B563D802F489786F0360A775378C9EAF1D7D892C6D7E3BB783391')
    sync=accepted(root/'plugins/shudnal-ConditionalConfigSync/ConditionalConfigSync.dll',
       '9E3AA79DE10B31A4EE06E7CD94FAF46D87B3BF3EC64EA3D15B07A396836F8B8A')
    yaml=accepted(root/'plugins/ValheimModding-YamlDotNet/YamlDotNet.dll',
       '9172F0758ED76963E0EDE3B5CA9A1FB5B82F64C7E7A92CB3A6DE39EFA933A668')
    warfare=accepted(cache/'Therzie-Warfare'/v/'Warfare.dll',
       'DA3FE9BDD6DA4382A2B842E7E1600F0E1A5681EF896179BD92D8ADA116C96F7E' if old else
       'A291F32A322C4F482933C797C759F7F27E60C223B374D22E30C00EB0E3C1F238')
    library=accepted(cache/'Therzie-TherzieLibrary'/('1.0.0' if old else '1.0.2')/'TherzieLibrary.dll',
       '3188CC7D302B794B2CC9AA9B579E1E1CA5CEF45DD4DFBA1F6E3DD6797CFF51E4' if old else
       '0FDDD6FAB5C4F377475A3F99915F27D7C31343584CB06152B04877FEDC439678')
    horse=accepted(root/'plugins/OdinPlus-OdinHorse/OdinHorse.dll',
       'C84F26225DBA2A12EDFC4515B420BAEDE4C4C69DA7E353537FD471D7C0721310')
    raft=cache/'zolantris-ValheimRAFT'/('5.1.4' if old else '6.0.4')/'plugins'
    plugin=accepted(raft/'ValheimRAFT.dll',
       '1E15930B847EE447E23831A67CDF1ABA7DA039547AA7AA347899AB10E523FEDD' if old else
       '5425A84A46191F2BB02912F850E30188358936466E425C1504214291EF57F2D4')
    companion=accepted(raft/'ValheimVehicles.dll',
       '021BB45FC0B155070658448E32988E42F5B21066F60F3BA908EBE0BDCA4D520B' if old else
       '45C2E11788B0BF1AACF79789D990ED2BFF184D07701EB26AE8FC73D2EF7B93F0')
    jotunn=accepted(root/'plugins/ValheimModding-Jotunn/Jotunn.dll',
       '14EC62013295BA8C7F01FD4548B4FBCCFD7C3947FEB1B1A813F291EC384C72EC')
    dll=accepted(runtime/'EmbedRuntime'/'mono-2.0-bdwgc.dll',
        '61FE54F7274AC8B607BC0598219BC1939664C558B03800BA54890E46C83268CF')
    if managed.resolve()!=managed or core.resolve()!=core:raise RuntimeError('Reference paths')
    if opts.synthetic:
        raft=runner.parent/'synthetic'/opts.synthetic
        accepted(raft/'ValheimVehicles.dll')
        accepted(raft/'ValheimRAFT.dll')
    for name in ('MONO_PATH','MONO_ENV_OPTIONS','MONO_CFG_DIR'):
        os.environ.pop(name,None)
    os.chdir(runner.parent)
    source=CDLL(str(dll))
    def api(name,result,*args):
        fn=getattr(source,'mono_'+name)
        fn.restype=result
        fn.argtypes=args
        return fn
    encode=lambda s:str(s).encode('utf-8')
    api('set_dirs',None,text,text)(encode(managed),encode(runtime/'etc'))
    api('set_assemblies_path',None,text)(b';'.join(map(encode,(managed,core,jotunn.parent,sync.parent,yaml.parent,raft))))
    api('config_parse',None,text)(None)
    domain=api('jit_init_version',ptr,text,text)(b'OathforgeOfflineChecks',b'v4.0.30319')
    if not domain:raise RuntimeError('Missing runtime')
    try:
        test=api('domain_assembly_open',ptr,ptr,text)(domain,encode(runner))
        if not test:raise RuntimeError('Could not open proof')
        vals=[encode(x) for x in (runner,warfare,horse,library,plugin,companion,trader)]
        if opts.synthetic:
            vals=[encode(x) for x in (runner,core,managed,'synthetic',raft,opts.synthetic)]
        elif opts.costs:
            vals=[encode(x) for x in (runner,core,managed)]
        argv=(text*(len(vals)+1))(*vals,None)
        return api('jit_exec',c_int,ptr,ptr,c_int,POINTER(text))(domain,test,len(vals),argv)
    finally:
        api('jit_cleanup',None,ptr)(domain)
if __name__=='__main__':sys.exit(main())

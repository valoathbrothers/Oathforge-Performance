"""Run our test executables against Valheim's Mono library. No game instance."""
from ctypes import c_char_p as String, c_int, c_void_p as Pointer, CDLL, POINTER
import hashlib, os, sys
from pathlib import Path

def check(p, digest=None):
    if not p.is_file() or p.resolve(strict=True)!=p:
        raise ValueError("Unexpected input "+p.name)
    if digest and hashlib.sha256(p.read_bytes()).hexdigest().upper()!=digest:
        raise ValueError("Changed "+p.name)
    return p

def run(executable, game_path, core_path):
    test=check(Path(executable).absolute())
    file=test.name
    if file not in ("SceneryTests.exe", "ContactTests40.exe", "FieldPolicyTests.exe", "SeasonalTests.exe"):
        raise ValueError("Expected an offline compatibility test")
    game=Path(game_path).resolve(strict=True)
    managed=game/"valheim_Data/Managed"
    runtime=game/"MonoBleedingEdge"
    core=Path(core_path).resolve(strict=True)
    check(managed/"assembly_valheim.dll","9D03AE0E9A4C3C891EAB1A2981B8892D43A8C5654F272864276EBBB12D8CC25C")
    check(core/"0Harmony.dll","1A21CC03424FC82C3DD1346905D16494536B9595AE4162228D99FB7C285C1031")
    check(core/"BepInEx.dll","18CAFFD2C09DC4E6A51FC13B4AF7FD2389251F2EC8ECDF8BF076B84A14FB991E")
    if file=="SeasonalTests.exe":
        check(core.parent/"plugins/RustyMods-Seasonality/Seasonality.dll",
              "21F74D5F7138BE942C688BD884FE4015CA9271FCA985CD1366FC34371891359B")
    if file=="ContactTests40.exe":
        check(core.parent/"plugins/zolantris-ValheimRAFT/ValheimVehicles.dll",
              "45C2E11788B0BF1AACF79789D990ED2BFF184D07701EB26AE8FC73D2EF7B93F0")
    if file in ("FieldPolicyTests.exe", "ContactTests40.exe"):
        check(core.parent/"plugins/MidnightMods-ValheimCommunityPatch/ValheimCommunityPatch.dll",
              "085373B2E03015A0C0029D05739F3A34C45C2EAFD11363A05F042AC5F1D49CFC")
    if file=="FieldPolicyTests.exe":
        check(core.parent/"plugins/shudnal-TradersExtended/TradersExtended.dll",
              "C973C480C91B563D802F489786F0360A775378C9EAF1D7D892C6D7E3BB783391")
    dll=check(runtime/"EmbedRuntime/mono-2.0-bdwgc.dll","61FE54F7274AC8B607BC0598219BC1939664C558B03800BA54890E46C83268CF")
    for key in ("MONO_PATH","MONO_ENV_OPTIONS","MONO_CFG_DIR"):
        os.environ.pop(key,None)
    os.chdir(core.parent/"plugins")
    lib=CDLL(str(dll))
    def api(key,result,*args):
        fn=getattr(lib,"mono_"+key)
        fn.argtypes=args
        fn.restype=result
        return fn
    b=lambda path:str(path).encode("utf-8")
    api("set_dirs",None,String,String)(b(managed),b(runtime/"etc"))
    api("set_assemblies_path",None,String)(b";".join(map(b,(managed,core))))
    api("config_parse",None,String)(None)
    domain=api("jit_init_version",Pointer,String,String)(b"OathforgeChecks",b"v4.0.30319")
    if not domain: raise RuntimeError("No Mono runtime")
    try:
        assembly=api("domain_assembly_open",Pointer,Pointer,String)(domain,b(test))
        if not assembly: raise RuntimeError("No executable")
        argv=(String*2)(b(test),None)
        return api("jit_exec",c_int,Pointer,Pointer,c_int,POINTER(String))(domain,assembly,1,argv)
    finally:
        api("jit_cleanup",None,Pointer)(domain)

if __name__=="__main__": sys.exit(run(*sys.argv[1:]))

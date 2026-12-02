param([string] $CheckAssembly = (Join-Path $PSScriptRoot '../dist/bin/Validation/Release/i18n-compatibility/netstandard2.1/ProbablyOverhaul.Validation.dll'))

$ErrorActionPreference = 'Stop'
$auditManaged = 'F:\Steam\steamapps\common\Probably Stolen\Probably Stolen_Data\Managed'
$auditChecks = (Resolve-Path -LiteralPath $CheckAssembly).Path
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class I18nMono {
 const string Lib = @"F:\Steam\steamapps\common\Probably Stolen\MonoBleedingEdge\EmbedRuntime\mono-2.0-bdwgc.dll";
 [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] public static extern void mono_set_assemblies_path(string path);
 [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] public static extern IntPtr mono_jit_init_version(string name, string version);
 [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] public static extern IntPtr mono_domain_assembly_open(IntPtr domain, string path);
 [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] public static extern IntPtr mono_assembly_get_image(IntPtr assembly);
 [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] public static extern IntPtr mono_class_from_name(IntPtr image, string space, string name);
 [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] public static extern IntPtr mono_class_get_method_from_name(IntPtr klass, string name, int count);
 [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] public static extern IntPtr mono_runtime_invoke(IntPtr method, IntPtr target, IntPtr args, out IntPtr error);
 [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] public static extern IntPtr mono_object_to_string(IntPtr obj, out IntPtr error);
 [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] public static extern IntPtr mono_string_to_utf8(IntPtr value);
}
'@
[I18nMono]::mono_set_assemblies_path("$auditManaged;$([System.IO.Path]::GetDirectoryName($auditChecks))")
$auditDomain = [I18nMono]::mono_jit_init_version('i18n-compatibility', 'v4.0.30319')
if ($auditDomain -eq [IntPtr]::Zero) { throw 'Mono initialization failed' }
$auditAssembly = [I18nMono]::mono_domain_assembly_open($auditDomain, $auditChecks)
if ($auditAssembly -eq [IntPtr]::Zero) { throw 'Mono could not load compatibility checks' }
$auditClass = [I18nMono]::mono_class_from_name([I18nMono]::mono_assembly_get_image($auditAssembly), '', 'Program')
$auditMethod = [I18nMono]::mono_class_get_method_from_name($auditClass, 'Main', 0)
if ($auditMethod -eq [IntPtr]::Zero) { throw 'Check entry point not found' }
$auditError = [IntPtr]::Zero
[void][I18nMono]::mono_runtime_invoke($auditMethod, [IntPtr]::Zero, [IntPtr]::Zero, [ref]$auditError)
if ($auditError -ne [IntPtr]::Zero) {
    $auditNested = [IntPtr]::Zero
    $auditText = [I18nMono]::mono_object_to_string($auditError, [ref]$auditNested)
    throw [System.Runtime.InteropServices.Marshal]::PtrToStringUTF8([I18nMono]::mono_string_to_utf8($auditText))
}

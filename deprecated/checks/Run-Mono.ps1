param(
    [string] $CheckAssembly = (Join-Path $PSScriptRoot '../dist/bin/Validation/Release/i18n-compatibility/netstandard2.1/ProbablyOverhaul.Validation.dll'),
    [string] $GameDir = ''
)

$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($GameDir)) {
    $GameDir = $env:GAME_DIR
}
if ([string]::IsNullOrWhiteSpace($GameDir)) {
    $dotEnv = Join-Path $PSScriptRoot '../../.env'
    if (Test-Path -LiteralPath $dotEnv) {
        foreach ($raw in Get-Content -LiteralPath $dotEnv -Encoding UTF8) {
            if ($raw -match '^\s*GAME_DIR\s*=\s*(?:"([^"\r\n]*)"|''([^''\r\n]*)''|([^#\r\n]*))') {
                $candidate = ($Matches[1] + $Matches[2] + $Matches[3]).Trim()
                if (-not [string]::IsNullOrWhiteSpace($candidate)) {
                    $GameDir = $candidate
                    break
                }
            }
        }
    }
}
if ([string]::IsNullOrWhiteSpace($GameDir)) {
    throw 'Missing game install path. Pass -GameDir or set GAME_DIR in the environment or repository .env.'
}
$auditManaged = Join-Path $GameDir 'Probably Stolen_Data\Managed'
$monoLib = (Join-Path $GameDir 'MonoBleedingEdge\EmbedRuntime\mono-2.0-bdwgc.dll').Replace('"', '""')
$auditChecks = (Resolve-Path -LiteralPath $CheckAssembly).Path
$typeSource = @'
using System;
using System.Runtime.InteropServices;
public static class I18nMono {
 const string Lib = @"__MONO_LIB__";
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
'@.Replace('__MONO_LIB__', $monoLib)
Add-Type -TypeDefinition $typeSource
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

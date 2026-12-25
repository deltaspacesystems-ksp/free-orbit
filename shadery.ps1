# Kompiluje shaders\*.vert i *.frag do SPIR-V (.spv). Uruchom po każdej
# zmianie shadera.
# shortcut: używa shaderc_shared.dll z innej gry na tym komputerze; po
# instalacji Vulkan SDK podaj -Shaderc z jego folderu Bin.
param(
    [string]$Shaderc = (Join-Path $env:LOCALAPPDATA `
        'Programs\Kitten Space Agency\shaderc_shared.dll')
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path $Shaderc)) {
    throw "Nie ma $Shaderc. Zainstaluj Vulkan SDK i podaj -Shaderc <ścieżka>."
}

Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

public static class Shaderc
{
    const string Library = "shaderc_shared";
    const int VulkanTarget = 0, OptimizeForSpeed = 2;
    const int VertexKind = 0, FragmentKind = 1;
    const uint Vulkan13 = (1u << 22) | (3u << 12);

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibraryW(string path);

    [DllImport(Library)]
    static extern IntPtr shaderc_compiler_initialize();

    [DllImport(Library)]
    static extern IntPtr shaderc_compile_options_initialize();

    [DllImport(Library)]
    static extern void shaderc_compile_options_set_target_env(
        IntPtr options, int target, uint version);

    [DllImport(Library)]
    static extern void shaderc_compile_options_set_optimization_level(
        IntPtr options, int level);

    [DllImport(Library, CharSet = CharSet.Ansi)]
    static extern IntPtr shaderc_compile_into_spv(
        IntPtr compiler, byte[] source, UIntPtr length, int kind,
        string file, string entryPoint, IntPtr options);

    [DllImport(Library)]
    static extern int shaderc_result_get_compilation_status(IntPtr result);

    [DllImport(Library)]
    static extern IntPtr shaderc_result_get_error_message(IntPtr result);

    [DllImport(Library)]
    static extern UIntPtr shaderc_result_get_length(IntPtr result);

    [DllImport(Library)]
    static extern IntPtr shaderc_result_get_bytes(IntPtr result);

    [DllImport(Library)]
    static extern void shaderc_result_release(IntPtr result);

    public static void Load(string path)
    {
        if (LoadLibraryW(path) == IntPtr.Zero)
            throw new Exception(
                "LoadLibrary: " + Marshal.GetLastWin32Error());
    }

    // Zwraca rozmiar zapisanego pliku .spv.
    public static int Compile(string file)
    {
        IntPtr options = shaderc_compile_options_initialize();
        shaderc_compile_options_set_target_env(
            options, VulkanTarget, Vulkan13);
        shaderc_compile_options_set_optimization_level(
            options, OptimizeForSpeed);
        byte[] source = new UTF8Encoding(false).GetBytes(WithIncludes(file));
        IntPtr result = shaderc_compile_into_spv(
            shaderc_compiler_initialize(), source, (UIntPtr)source.Length,
            file.EndsWith(".vert") ? VertexKind : FragmentKind,
            Path.GetFileName(file), "main", options);
        if (shaderc_result_get_compilation_status(result) != 0)
            throw new Exception(Marshal.PtrToStringAnsi(
                shaderc_result_get_error_message(result)));

        byte[] code = new byte[(int)shaderc_result_get_length(result)];
        Marshal.Copy(
            shaderc_result_get_bytes(result), code, 0, code.Length);
        shaderc_result_release(result);
        File.WriteAllBytes(file + ".spv", code);
        return code.Length;
    }

    // Wstawia pliki w miejsce #include. #line zachowuje numery linii
    // głównego pliku w komunikatach o błędach.
    static string WithIncludes(string file)
    {
        string folder = Path.GetDirectoryName(file);
        string[] lines = File.ReadAllLines(file);
        for (int i = 0; i < lines.Length; i++)
        {
            Match include =
                Regex.Match(lines[i], "^#include \"(.+)\"$");
            if (!include.Success) continue;
            string path = Path.Combine(folder, include.Groups[1].Value);
            lines[i] = File.ReadAllText(path) + "\n#line " + (i + 2);
        }
        return string.Join("\n", lines);
    }
}
'@

[Shaderc]::Load($Shaderc)
Get-ChildItem "$PSScriptRoot\shaders\*" -Include *.vert, *.frag |
    ForEach-Object { "$($_.Name): $([Shaderc]::Compile($_.FullName)) B" }

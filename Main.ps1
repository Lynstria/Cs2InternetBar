[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$RepoRaw = "https://raw.githubusercontent.com/Lynstria/Cs2InternetBar/main/src"
$SourceFiles = @(
    "VdfParser.cs",
    "CliOptions.cs",
    "Cs2Locator.cs",
    "Cs2Applier.cs",
    "WinOptimizer.cs",
    "Program.cs"
)

if (-not ([System.Management.Automation.PSTypeName]'Cibo.Program').Type) {
    $UseLocal = (-not [string]::IsNullOrEmpty($PSScriptRoot)) -and (Test-Path (Join-Path $PSScriptRoot "src\Program.cs"))

    $SourceParts = foreach ($File in $SourceFiles) {
        if ($UseLocal) {
            [IO.File]::ReadAllText((Join-Path $PSScriptRoot "src\$File"), [Text.Encoding]::UTF8)
        } else {
            Invoke-RestMethod -Uri "$RepoRaw/$File" -ErrorAction Stop
        }
    }

    $CombinedSource = $SourceParts -join [Environment]::NewLine
    Add-Type -TypeDefinition $CombinedSource -ReferencedAssemblies System.Windows.Forms,System.ServiceProcess,System.Drawing -ErrorAction Stop
}

$rc = [Cibo.Program]::Main([string[]]$args)
$global:LASTEXITCODE = $rc
if (-not [string]::IsNullOrEmpty($PSScriptRoot)) {
    exit $rc
}

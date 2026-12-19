[CmdletBinding()]
param(
    [Parameter()]
    [string]$ApiKey,

    [Parameter()]
    [string]$Endpoint,

    [Parameter()]
    [string]$EnvFile,

    [Parameter()]
    [ValidateRange(1, 65535)]
    [int]$Port = 5055
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Read-RequiredValue {
    param(
        [Parameter(Mandatory)]
        [string]$Prompt,

        [Parameter()]
        [string]$CurrentValue
    )

    if (-not [string]::IsNullOrWhiteSpace($CurrentValue)) {
        return $CurrentValue.Trim()
    }

    while ($true) {
        $value = Read-Host -Prompt $Prompt
        if (-not [string]::IsNullOrWhiteSpace($value)) {
            return $value.Trim()
        }

        Write-Warning 'A value is required.'
    }
}

function Read-RequiredSecret {
    param([Parameter(Mandatory)][string]$Prompt)

    while ($true) {
        $secureValue = Read-Host -Prompt $Prompt -AsSecureString
        if ($secureValue.Length -gt 0) {
            $pointer = [IntPtr]::Zero
            try {
                $pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secureValue)
                return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer)
            }
            finally {
                if ($pointer -ne [IntPtr]::Zero) {
                    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer)
                }
                $secureValue.Dispose()
            }
        }

        Write-Warning 'A value is required.'
    }
}

function ConvertTo-EnvValue {
    param([Parameter(Mandatory)][string]$Value)

    # Quote values so special characters (including # and spaces) remain literal.
    $escaped = $Value.Replace('\', '\\').Replace('"', '\"')
    return '"' + $escaped + '"'
}

function ConvertFrom-EnvValue {
    param([Parameter(Mandatory)][string]$Value)

    $trimmed = $Value.Trim()
    if ($trimmed.Length -ge 2 -and
        (($trimmed.StartsWith('"') -and $trimmed.EndsWith('"')) -or
         ($trimmed.StartsWith("'") -and $trimmed.EndsWith("'")))) {
        $quote = $trimmed.Substring(0, 1)
        $inner = $trimmed.Substring(1, $trimmed.Length - 2)

        if ($quote -eq '"') {
            return $inner.Replace('\"', '"').Replace('\\', '\')
        }

        return $inner
    }

    # Unquoted .env values may use an inline comment after whitespace.
    return ($trimmed -replace '\s+#.*$', '').Trim()
}

function Set-EnvEntry {
    param(
        [Parameter(Mandatory)]
        [System.Collections.Generic.List[string]]$Lines,

        [Parameter(Mandatory)]
        [string]$Name,

        [Parameter(Mandatory)]
        [string]$Value
    )

    $replacement = "$Name=$(ConvertTo-EnvValue -Value $Value)"
    $pattern = '^\s*' + [regex]::Escape($Name) + '\s*='
    $matches = @()

    for ($index = 0; $index -lt $Lines.Count; $index++) {
        if ($Lines[$index] -match $pattern) {
            $matches += $index
        }
    }

    if ($matches.Count -eq 0) {
        $Lines.Add($replacement)
        return
    }

    $first = $matches[0]
    $Lines[$first] = $replacement

    # Remove duplicate definitions to avoid ambiguous configuration.
    for ($matchIndex = $matches.Count - 1; $matchIndex -ge 1; $matchIndex--) {
        $Lines.RemoveAt($matches[$matchIndex])
    }
}

function Import-EnvFile {
    param([Parameter(Mandatory)][string]$Path)

    foreach ($line in [System.IO.File]::ReadAllLines($Path)) {
        if ([string]::IsNullOrWhiteSpace($line) -or $line.TrimStart().StartsWith('#')) {
            continue
        }

        if ($line -match '^\s*([A-Za-z_][A-Za-z0-9_.-]*)\s*=\s*(.*)$') {
            $name = $Matches[1]
            $value = ConvertFrom-EnvValue -Value $Matches[2]
            [Environment]::SetEnvironmentVariable($name, $value, 'Process')
        }
    }
}

try {
    # Resolve the repository root from this script's location, not the caller's working directory.
    $repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
    $serverProject = Join-Path $repositoryRoot 'src/server/AutoMAUI.Server/AutoMAUI.Server.csproj'

    if ([string]::IsNullOrWhiteSpace($EnvFile)) {
        $EnvFile = Join-Path $repositoryRoot '.env'
    }
    elseif (-not [System.IO.Path]::IsPathRooted($EnvFile)) {
        $EnvFile = Join-Path $repositoryRoot $EnvFile
    }

    $EnvFile = [System.IO.Path]::GetFullPath($EnvFile)

    if (-not (Test-Path -LiteralPath $serverProject -PathType Leaf)) {
        throw "AutoMAUI.Server project was not found at '$serverProject'."
    }

    if ([string]::IsNullOrWhiteSpace($ApiKey)) {
        $ApiKey = Read-RequiredSecret -Prompt 'Colab inference API key'
    }
    else {
        $ApiKey = $ApiKey.Trim()
    }

    $Endpoint = Read-RequiredValue -Prompt 'Colab OpenAI-compatible base endpoint URL' -CurrentValue $Endpoint

    $parsedEndpoint = $null
    if (-not [Uri]::TryCreate($Endpoint, [UriKind]::Absolute, [ref]$parsedEndpoint) -or
        $parsedEndpoint.Scheme -notin @('http', 'https')) {
        throw 'Endpoint must be an absolute HTTP or HTTPS URL.'
    }

    $Endpoint = $Endpoint.TrimEnd('/')

    $envDirectory = Split-Path -Parent $EnvFile
    if (-not (Test-Path -LiteralPath $envDirectory -PathType Container)) {
        New-Item -ItemType Directory -Path $envDirectory -Force | Out-Null
    }

    $lines = [System.Collections.Generic.List[string]]::new()
    if (Test-Path -LiteralPath $EnvFile -PathType Leaf) {
        foreach ($line in [System.IO.File]::ReadAllLines($EnvFile)) {
            $lines.Add($line)
        }
    }

    # ASP.NET Core maps double-underscore environment variables to nested configuration keys.
    Set-EnvEntry -Lines $lines -Name 'Inference__Provider' -Value 'OpenAiCompatibleHttp'
    Set-EnvEntry -Lines $lines -Name 'Inference__ApiKey' -Value $ApiKey
    Set-EnvEntry -Lines $lines -Name 'Inference__Endpoint' -Value $Endpoint

    # Write UTF-8 without BOM, then load every .env entry into this PowerShell process.
    $utf8NoBom = [System.Text.UTF8Encoding]::new($false)
    [System.IO.File]::WriteAllLines($EnvFile, $lines, $utf8NoBom)
    Import-EnvFile -Path $EnvFile

    # Reassert the required values so they override any duplicate/formatting edge cases.
    $env:Inference__Provider = 'OpenAiCompatibleHttp'
    $env:Inference__ApiKey = $ApiKey
    $env:Inference__Endpoint = $Endpoint
    $env:ASPNETCORE_ENVIRONMENT = 'Development'

    $listenUrl = "http://0.0.0.0:$Port"

    Write-Host ''
    Write-Host 'AutoMAUI.Server configuration updated.' -ForegroundColor Green
    Write-Host "Environment file: $EnvFile"
    Write-Host "Inference endpoint: $Endpoint"
    Write-Host "Listening on: $listenUrl"
    Write-Host 'API key: configured (value hidden)'
    Write-Host ''
    Write-Host 'Starting AutoMAUI.Server. Press Ctrl+C to stop.' -ForegroundColor Cyan

    Push-Location $repositoryRoot
    try {
        dotnet run --project $serverProject --no-launch-profile -- --urls $listenUrl
        if ($LASTEXITCODE -ne 0) {
            throw "dotnet run failed with exit code $LASTEXITCODE."
        }
    }
    finally {
        Pop-Location
    }
}
catch {
    Write-Error $_
    exit 1
}

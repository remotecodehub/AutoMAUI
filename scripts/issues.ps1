$ErrorActionPreference = "Stop"

$Repo = "remotecodehub/AutoMAUI"
$Owner = "remotecodehub"
$Branch = "feature/pavimentation"

# Estimativas iniciais: prioridade, horas e pontos.
$IssuePlan = @{
    1  = @{ Priority = "P1"; Estimate = 8;  Points = 5 }
    2  = @{ Priority = "P2"; Estimate = 8;  Points = 5 }
    3  = @{ Priority = "P2"; Estimate = 8;  Points = 5 }
    4  = @{ Priority = "P2"; Estimate = 8;  Points = 5 }
    5  = @{ Priority = "P2"; Estimate = 8;  Points = 5 }
    6  = @{ Priority = "P2"; Estimate = 5;  Points = 3 }
    7  = @{ Priority = "P2"; Estimate = 13; Points = 8 }
    8  = @{ Priority = "P2"; Estimate = 13; Points = 8 }
    9  = @{ Priority = "P2"; Estimate = 13; Points = 8 }
    10 = @{ Priority = "P2"; Estimate = 8;  Points = 5 }
    11 = @{ Priority = "P2"; Estimate = 8;  Points = 5 }
    12 = @{ Priority = "P2"; Estimate = 8;  Points = 5 }
    13 = @{ Priority = "P2"; Estimate = 13; Points = 8 }
    14 = @{ Priority = "P2"; Estimate = 8;  Points = 5 }
    15 = @{ Priority = "P2"; Estimate = 5;  Points = 3 }
    16 = @{ Priority = "P2"; Estimate = 8;  Points = 5 }
}

function Invoke-GhJson {
    param(
        [Parameter(Mandatory)]
        [string[]] $Arguments
    )

    $output = & gh @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "Falha executando gh $($Arguments -join ' ')"
    }

    return ($output | Out-String | ConvertFrom-Json)
}

# Confirma autenticação e acesso ao repositório.
& gh auth status
if ($LASTEXITCODE -ne 0) {
    throw "Autentique-se com 'gh auth login' antes de continuar."
}

# Confirma que a branch existe no repositório remoto.
$branchRef = Invoke-GhJson @(
    "api",
    "repos/$Repo/branches/$Branch"
)

Write-Host "Branch remota encontrada: $($branchRef.name)"

# Localiza as issues [FEATURE] e verifica que os números esperados existem.
$issues = Invoke-GhJson @(
    "issue", "list",
    "--repo", $Repo,
    "--state", "all",
    "--limit", "100",
    "--json", "number,title,labels"
)

$featureIssues = @(
    $issues | Where-Object {
        $_.title -like "[[]FEATURE[]]*"
    }
)

$expectedNumbers = @($IssuePlan.Keys | ForEach-Object { [int]$_ } | Sort-Object)
$actualNumbers = @($featureIssues | ForEach-Object { [int]$_.number } | Sort-Object)

if (Compare-Object $expectedNumbers $actualNumbers) {
    throw "A lista de issues [FEATURE] não corresponde às issues 1–16 esperadas. Nenhuma alteração foi feita."
}

# Seleciona o projeto explicitamente para evitar modificar o projeto errado.
$projects = Invoke-GhJson @(
    "project", "list",
    "--owner", $Owner,
    "--format", "json",
    "--limit", "100"
)

$projects.projects | Select-Object number, title, id | Format-Table

$projectNumber = [int](Read-Host "Informe o número do GitHub Project que contém as issues")
$project = $projects.projects | Where-Object { $_.number -eq $projectNumber }

if (-not $project) {
    throw "Projeto $projectNumber não encontrado para $Owner."
}

# Lê os campos do projeto para obter nomes e opções reais.
$fields = Invoke-GhJson @(
    "project", "field-list",
    "$projectNumber",
    "--owner", $Owner,
    "--format", "json"
)

$fields | ConvertTo-Json -Depth 10

Write-Host ""
Write-Host "Confira os nomes e opções dos campos Priority, Estimate e Points."
Write-Host "O script não altera campos personalizados sem que você confirme os nomes."

$priorityField = Read-Host "Nome exato do campo de prioridade"
$estimateField = Read-Host "Nome exato do campo de estimativa (horas)"
$pointsField = Read-Host "Nome exato do campo de pontos"

$priorityOptions = Read-Host "Opção de prioridade correspondente a P1"
$normalPriority = Read-Host "Opção de prioridade correspondente a P2"

# Resolve opções de prioridade pelo nome.
$fieldData = $fields.fields
$priorityDefinition = $fieldData | Where-Object { $_.name -eq $priorityField }
$estimateDefinition = $fieldData | Where-Object { $_.name -eq $estimateField }
$pointsDefinition = $fieldData | Where-Object { $_.name -eq $pointsField }

if (-not $priorityDefinition -or -not $estimateDefinition -or -not $pointsDefinition) {
    throw "Um ou mais campos não foram encontrados. Confira os nomes exibidos acima."
}

# Confirma a correspondência dos nomes de opções antes de executar alterações.
$priorityDefinition | ConvertTo-Json -Depth 10
$estimateDefinition | ConvertTo-Json -Depth 10
$pointsDefinition | ConvertTo-Json -Depth 10

$confirmation = Read-Host "Digite CONFIGURAR para atribuir os tipos e atualizar os campos do projeto"
if ($confirmation -cne "CONFIGURAR") {
    throw "Operação cancelada."
}

# 1. Define o tipo de todas as issues.
foreach ($issue in $featureIssues) {
    Write-Host "Definindo Issue #$($issue.number) como Feature..."
    & gh issue edit $issue.number --repo $Repo --type "Feature"
    if ($LASTEXITCODE -ne 0) {
        throw "Falha ao definir o tipo da issue #$($issue.number)."
    }
}

# 2. Atualiza os campos do projeto.
foreach ($issue in $featureIssues) {
    $number = [int]$issue.number
    $plan = $IssuePlan[$number]
    $priority = if ($number -eq 1) { $priorityOptions } else { $normalPriority }
    $url = "https://github.com/$Repo/issues/$number"

    Write-Host "Atualizando prioridade, estimativa e pontos da issue #$number..."

    & gh project item-edit $projectNumber `
        --owner $Owner `
        --url $url `
        --field $priorityField `
        --value $priority

    if ($LASTEXITCODE -ne 0) {
        throw "Falha ao atualizar prioridade da issue #$number."
    }

    & gh project item-edit $projectNumber `
        --owner $Owner `
        --url $url `
        --field $estimateField `
        --number $plan.Estimate

    if ($LASTEXITCODE -ne 0) {
        throw "Falha ao atualizar estimativa da issue #$number."
    }

    & gh project item-edit $projectNumber `
        --owner $Owner `
        --url $url `
        --field $pointsField `
        --number $plan.Points

    if ($LASTEXITCODE -ne 0) {
        throw "Falha ao atualizar pontos da issue #$number."
    }
}

# 3. Vincula a branch à issue #1.
# Se a versão instalada suportar a operação para uma branch existente,
# este comando poderá ser usado para criar a associação.
Write-Host "Tentando associar a branch existente à issue #1..."
& gh issue develop 1 --repo $Repo --name $Branch

if ($LASTEXITCODE -ne 0) {
    Write-Warning @"
O GitHub CLI não conseguiu associar a branch existente.
Não foi criada outra branch automaticamente.
Verifique 'gh issue develop 1 --repo $Repo --list' e a associação Development
da issue #1 na interface do GitHub.
"@
}

Write-Host ""
Write-Host "Processo concluído. Revise os campos na interface do GitHub Projects."

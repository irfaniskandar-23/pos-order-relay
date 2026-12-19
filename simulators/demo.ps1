<#
.SYNOPSIS
    Tells the outage story with the Grab simulator, or runs one of its commands (M5).

.DESCRIPTION
    `outage`, the default, runs docs/engineering/demo.md's outage script in order and ends with the tally.
    It pauses twice: before the POS comes back, and for steps 8 and 9 on the ops page.
    Any other name runs that one simulator command: ready, burst [count], resend, edit, invalid,
    pos-error [count], pos-outage on|off, tally, clear, help.

    -Target Local, the default, uses the stack from `aspire run`. Press Start on demo-data in the
    Aspire dashboard first, so the Kopi Kita stores exist.
    -Target Azure looks up the addresses, the Key Vault secrets and an admin token with your
    `az login`. Nothing about Azure is in the repo, so only someone with access to the vault can run it.

.EXAMPLE
    ./simulators/demo.ps1
    ./simulators/demo.ps1 outage -Target Azure
    ./simulators/demo.ps1 burst 5
    ./simulators/demo.ps1 pos-outage off -Target Azure
#>
#Requires -Version 7.4
param(
    [Parameter(Position = 0)]
    [string] $Scenario = 'outage',

    [ValidateSet('Local', 'Azure')]
    [string] $Target = 'Local',

    # What follows the command, such as the count in `burst 5`.
    [Parameter(Position = 1, ValueFromRemainingArguments)]
    [string[]] $Rest = @(),

    [string] $ResourceGroup = 'pos-order-relay'
)

$ErrorActionPreference = 'Stop'

$project = Join-Path $PSScriptRoot 'GrabSimulator/GrabSimulator.csproj'
$recordFolder = Join-Path ([System.IO.Path]::GetTempPath()) 'pos-order-relay-demo'
$adminApiName = 'order-plane-admin-api'

# On Azure, orders use 5 tries over about 15 minutes and waiting orders drain within 15 (demo design).
$azureTallyWait = '00:20:00'

function Build-Simulator {
    Write-Host 'Building the Grab simulator...'
    dotnet build $project --nologo --verbosity quiet | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw 'The Grab simulator did not build: see the errors above.'
    }

    $path = dotnet msbuild $project -getProperty:TargetPath
    return $path.Trim()
}

function Invoke-Simulator([string[]] $arguments) {
    dotnet $script:simulator @arguments | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw "The simulator's '$($arguments[0])' did not go well: see the lines above."
    }
}

# Stops before anything is sent when az isn't signed in or a read is refused.
function Get-AzureValue([string] $what, [string[]] $arguments) {
    $value = az @arguments --output tsv --only-show-errors 2>$null
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($value)) {
        throw "Couldn't read $what. Sign in with 'az login', with access to the '$ResourceGroup' resource group and its Key Vault."
    }

    return "$value".Trim()
}

function Get-VaultSecret([string] $vault, [string] $name) {
    return Get-AzureValue "the secret $name" @('keyvault', 'secret', 'show', '--vault-name', $vault, '--name', $name, '--query', 'value')
}

# The values live only in this PowerShell session, and are removed when the script ends.
function Set-AzureTarget {
    Write-Host 'Looking up Azure with your az login...'
    $orderPlane = Get-AzureValue "the order plane's address" @('functionapp', 'list', '--resource-group', $ResourceGroup, '--query', "[?starts_with(name, 'order-plane-')] | [0].defaultHostName")
    $mockPos = Get-AzureValue "the mock POS's address" @('webapp', 'list', '--resource-group', $ResourceGroup, '--query', "[?starts_with(name, 'mock-pos-')] | [0].defaultHostName")
    $vault = Get-AzureValue 'the Key Vault' @('keyvault', 'list', '--resource-group', $ResourceGroup, '--query', "[?starts_with(name, 'posrelay-')] | [0].name")
    $adminApi = Get-AzureValue "the admin API's client ID" @('ad', 'app', 'list', '--display-name', $adminApiName, '--query', '[0].appId')

    $env:GrabSimulator__OrderPlaneUrl = "https://$orderPlane"
    $env:GrabSimulator__MockPosUrl = "https://$mockPos"
    $env:GrabSimulator__ClientId = Get-VaultSecret $vault 'Simulator--ClientId'
    $env:GrabSimulator__ClientSecret = Get-VaultSecret $vault 'Simulator--ClientSecret'
    $env:GrabSimulator__PosKey = Get-VaultSecret $vault 'PosKeys--1042'
    $env:GrabSimulator__SwitchKey = Get-VaultSecret $vault 'MockPos--SwitchKey'
    $env:GrabSimulator__AdminToken = Get-AzureValue 'an admin token (you need the Orders.Admin role)' @('account', 'get-access-token', '--scope', "api://$adminApi/.default", '--query', 'accessToken')
    $env:GrabSimulator__TallyWait = $azureTallyWait
    Write-Host "Sending to $orderPlane."
}

function Write-Step([string] $number, [string] $text) {
    Write-Host ''
    Write-Host "Step $number. $text" -ForegroundColor Cyan
}

function Wait-Presenter([string] $text) {
    Write-Host ''
    Write-Host $text -ForegroundColor Yellow
    Read-Host 'Press Enter to go on' | Out-Null
}

# docs/engineering/demo.md, the outage script, step by step.
function Invoke-Outage {
    $outageOn = $false
    try {
        Write-Step 0 'Warm-up: wake the free-tier database.'
        Invoke-Simulator 'ready'

        Write-Step 1 'A lunch rush: each order is saved within 10 seconds (S1).'
        Invoke-Simulator 'burst', '10'

        Write-Step 2 "The POS goes down: its pos-outage switch is on."
        Invoke-Simulator 'pos-outage', 'on'
        $outageOn = $true

        Write-Step 3 'More orders arrive. They wait as retries, the stores'' breakers open, and the alert fires (S2).'
        Invoke-Simulator 'burst', '6'

        Write-Step 4 'Grab resends an order, and sends an older edit late: the POS still gets one order each, holding the newest edit (S3, S4).'
        Invoke-Simulator 'resend'
        Invoke-Simulator 'edit'

        Write-Step 5 'An order the POS cannot take is kept out at once, with a reason (S5).'
        Invoke-Simulator 'invalid'

        Wait-Presenter 'The POS is down and orders are waiting: show them on the ops page. On Azure, the alert e-mail takes about 5 minutes.'

        Write-Step 6 'The POS is back. The health check finds it answering, and waiting orders drain by themselves.'
        Invoke-Simulator 'pos-outage', 'off'
        $outageOn = $false

        Write-Step 7 'Orders with item ZZERR1, which the POS always fails: they end FAILED.'
        Invoke-Simulator 'pos-error', '3'

        Wait-Presenter "Steps 8 and 9 on the ops page: filter to Needs attention, open one order and copy its payload. As admin, choose 'Re-run all N matching' for the FAILED cause. The ZZERR1 orders fail again: the POS still refuses them."

        Write-Step 10 'The tally: every order is in the POS once, or kept out on purpose, and none is lost (SM-2).'
        Invoke-Simulator 'tally'
    }
    finally {
        if ($outageOn) {
            Write-Host 'Switching the POS back on, so it is not left down.'
            dotnet $script:simulator pos-outage off | Out-Host
        }
    }
}

$saved = @{}
foreach ($variable in Get-ChildItem 'Env:GrabSimulator__*') {
    $saved[$variable.Name] = $variable.Value
}

try {
    $script:simulator = Build-Simulator

    if ($Target -eq 'Azure') {
        Set-AzureTarget
    }

    $targetName = $Target.ToLowerInvariant()
    if ($Scenario -eq 'outage') {
        $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
        $env:GrabSimulator__RecordFile = Join-Path $recordFolder "outage-$targetName-$stamp.jsonl"
        Invoke-Outage
    }
    else {
        $env:GrabSimulator__RecordFile = Join-Path $recordFolder "$targetName-orders.jsonl"
        Invoke-Simulator (@($Scenario) + $Rest)
    }
}
finally {
    Remove-Item 'Env:GrabSimulator__*' -ErrorAction SilentlyContinue
    foreach ($name in $saved.Keys) {
        Set-Item "Env:$name" $saved[$name]
    }
}

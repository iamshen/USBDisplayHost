$ErrorActionPreference = "Stop"
$revision = "b6899130750c553d02b74e67cd14a56b7bc8564e"
$output = Join-Path $PSScriptRoot "../../.artifacts/AgentQuota"
$checkout = Join-Path $output $revision
if (!(Test-Path "$checkout/.git")) {
    git init -q $checkout
    if ($LASTEXITCODE) { throw "git init failed" }
}
Push-Location $checkout
try {
    if ((git rev-parse --verify -q HEAD) -ne $revision) {
        git fetch -q --depth=1 https://github.com/murongg/cove.git $revision
        if ($LASTEXITCODE) { throw "Cove fetch failed" }
        git checkout -q --detach $revision
        if ($LASTEXITCODE) { throw "Cove checkout failed" }
    }
    git diff --quiet $revision --
    if ($LASTEXITCODE) { throw "Modified Cove checkout" }
    Copy-Item "$PSScriptRoot/main.go" usbquota.go
    $env:GOWORK = "off"
    go build -mod=readonly -trimpath -ldflags="-s -w" -o "$output/AgentQuota.exe" usbquota.go
    if ($LASTEXITCODE) { throw "AgentQuota build failed" }
} finally { Pop-Location }

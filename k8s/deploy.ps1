# Deploys one image tag of the three services to Kubernetes, waits until they run, and checks their health.
# Jenkins runs this after pushing the images. By hand, from the repository root:
#   powershell -ExecutionPolicy Bypass -File k8s\deploy.ps1 -Tag latest
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[A-Za-z0-9_][A-Za-z0-9._-]*$')]
    [string]$Tag,

    # Named explicitly, so this can never deploy to another cluster that kubectl happens to point at.
    [string]$Context = 'docker-desktop',

    [int]$TimeoutSeconds = 180
)

$ErrorActionPreference = 'Stop'
$namespace = 'ecommerce'
$services = 'order-service', 'payment-service', 'inventory-service'

# kubectl reports failure through its exit code, which PowerShell ignores unless it is checked.
function Assert-Success([string]$what) {
    if ($LASTEXITCODE -ne 0) { throw "$what failed (kubectl exit code $LASTEXITCODE)." }
}

try {
    Write-Host "== Checking that the cluster '$Context' answers"
    kubectl --context $Context get nodes
    Assert-Success 'Reaching the cluster'

    Write-Host "== Applying the manifests with image tag '$Tag'"
    $manifests = kubectl kustomize $PSScriptRoot
    Assert-Success 'Reading the manifests'
    $file = [IO.Path]::GetTempFileName()
    try {
        [IO.File]::WriteAllLines($file, [string[]]($manifests -replace ':IMAGE_TAG$', ":$Tag"))
        kubectl --context $Context apply -f $file
        Assert-Success 'Applying the manifests'
    }
    finally {
        Remove-Item $file
    }

    foreach ($service in $services) {
        Write-Host "== Waiting for $service"
        kubectl --context $Context -n $namespace rollout status "deployment/$service" "--timeout=${TimeoutSeconds}s"
        if ($LASTEXITCODE -ne 0) {
            Write-Host "== $service did not start. Its pod, events and last log lines:"
            kubectl --context $Context -n $namespace describe pods -l "app=$service"
            kubectl --context $Context -n $namespace logs -l "app=$service" --tail=50
            throw "$service did not become ready within $TimeoutSeconds seconds."
        }
    }

    # Through the Kubernetes API, so it also proves that each Service finds its pod. No port has to be opened.
    foreach ($service in $services) {
        Write-Host "== Health of $service"
        kubectl --context $Context get --raw "/api/v1/namespaces/$namespace/services/http:${service}:http/proxy/health/ready"
        Assert-Success "Health check of $service"
        Write-Host ''
    }

    Write-Host "== Deployed '$Tag'"
    kubectl --context $Context -n $namespace get deployments -o wide
}
catch {
    Write-Host "DEPLOY FAILED: $_"
    exit 1
}

pipeline {
    agent { label 'windows-docker-desktop' }

    options {
        disableConcurrentBuilds()
        timestamps()
    }

    environment {
        INVENTORY_IMAGE = 'scm-4107-inventory:1.0.0'
        ORDER_IMAGE = 'scm-4107-order:1.0.0'
    }

    stages {
        stage('Verify Docker Desktop') {
            steps {
                powershell '''
$ErrorActionPreference = 'Stop'

$dockerContext = (docker context show).Trim()
if ($LASTEXITCODE -ne 0 -or $dockerContext -ne 'desktop-linux') {
    throw "Expected Docker context 'desktop-linux'; found '$dockerContext'."
}

$kubernetesContext = (kubectl config current-context).Trim()
if ($LASTEXITCODE -ne 0 -or $kubernetesContext -ne 'docker-desktop') {
    throw "Expected Kubernetes context 'docker-desktop'; found '$kubernetesContext'."
}

kubectl wait --for=condition=Ready node/docker-desktop --timeout=120s
if ($LASTEXITCODE -ne 0) {
    throw 'Docker Desktop Kubernetes node is not Ready.'
}
'''
            }
        }

        stage('Build and test') {
            steps {
                bat 'dotnet restore SCM-4107.slnx'
                bat 'dotnet build SCM-4107.slnx --configuration Release --no-restore'
                bat 'dotnet test SCM-4107.slnx --configuration Release --no-build --no-restore'
            }
        }

        stage('Build Docker images') {
            steps {
                bat 'docker build --tag %INVENTORY_IMAGE% --file InventoryService\\Dockerfile .'
                bat 'docker build --tag %ORDER_IMAGE% --file OrderService\\Dockerfile .'
            }
        }

        stage('Deploy to Kubernetes') {
            steps {
                withCredentials([string(credentialsId: 'scm-4107-jwt-signing-key', variable: 'JWT_SIGNING_KEY')]) {
                    powershell '''
$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($env:JWT_SIGNING_KEY)) {
    throw 'The scm-4107-jwt-signing-key Jenkins credential is empty.'
}

kubectl apply -f .\\k8s\\namespace.yaml
if ($LASTEXITCODE -ne 0) {
    throw 'Namespace apply failed.'
}

$keyBytes = [System.Text.Encoding]::UTF8.GetBytes($env:JWT_SIGNING_KEY)
$encodedKey = [Convert]::ToBase64String($keyBytes)
$secretDocument = @{
    apiVersion = 'v1'
    kind = 'Secret'
    metadata = @{
        name = 'scm-4107-jwt'
        namespace = 'scm-4107'
    }
    type = 'Opaque'
    data = @{
        'signing-key' = $encodedKey
    }
}
$secretDocument | ConvertTo-Json -Depth 5 -Compress | kubectl apply -f -
if ($LASTEXITCODE -ne 0) {
    throw 'JWT Secret apply failed.'
}
$keyBytes = $null
$encodedKey = $null
$secretDocument = $null

kubectl apply -f .\\k8s\\inventory.yaml
if ($LASTEXITCODE -ne 0) {
    throw 'Inventory manifest apply failed.'
}
kubectl rollout restart deployment/inventory -n scm-4107
if ($LASTEXITCODE -ne 0) {
    throw 'Inventory Deployment restart failed.'
}
kubectl rollout status deployment/inventory -n scm-4107 --timeout=180s
if ($LASTEXITCODE -ne 0) {
    throw 'Inventory Deployment did not become ready.'
}

kubectl apply -f .\\k8s\\order.yaml
if ($LASTEXITCODE -ne 0) {
    throw 'Order manifest apply failed.'
}
kubectl rollout restart deployment/order -n scm-4107
if ($LASTEXITCODE -ne 0) {
    throw 'Order Deployment restart failed.'
}
kubectl rollout status deployment/order -n scm-4107 --timeout=180s
if ($LASTEXITCODE -ne 0) {
    throw 'Order Deployment did not become ready.'
}

kubectl wait --for=condition=Ready pod -l app=inventory -n scm-4107 --timeout=180s
if ($LASTEXITCODE -ne 0) {
    throw 'Inventory pod did not become Ready.'
}
kubectl wait --for=condition=Ready pod -l app=order -n scm-4107 --timeout=180s
if ($LASTEXITCODE -ne 0) {
    throw 'Order pod did not become Ready.'
}
kubectl get pods -n scm-4107 -o wide
if ($LASTEXITCODE -ne 0) {
    throw 'Could not list deployed pods.'
}
'''
                }
            }
        }
    }
}

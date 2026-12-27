// Builds and tests Microservices.sln (Order, Payment and Inventory services).
// Needs a Windows agent with the .NET 8 SDK (or later, plus the .NET 8 runtimes) on the PATH.
// Pull requests into main must pass this build before they can be merged.
// On main only, it then builds one Docker image per service and pushes it to the local registry on this PC
// (docker-compose.registry.yml), and deploys those images to the Kubernetes cluster of Docker Desktop (k8s folder).
// Those stages need Docker Desktop running in Linux-container mode with Kubernetes enabled, and a Jenkins
// "Secret file" credential with the id "kubeconfig" (see "Deploying to Kubernetes" in README.md).
pipeline {
    agent any

    options {
        disableConcurrentBuilds() // two builds of main must not deploy at the same time
    }

    stages {
        stage('Restore') {
            steps {
                bat 'dotnet restore Microservices.sln'
            }
        }

        stage('Build') {
            steps {
                bat 'dotnet build Microservices.sln -c Release --no-restore'
            }
        }

        stage('Test') {
            steps {
                bat 'dotnet test Microservices.sln -c Release --no-build'
            }
        }

        // Pull request builds are named PR-<number>, so they never get past this "when".
        stage('Release') {
            when { branch 'main' }
            environment {
                REGISTRY = 'localhost:5000'
                IMAGE_TAG = "${env.GIT_COMMIT.substring(0, 7)}" // short git commit
            }
            stages {
                stage('Build images') {
                    steps {
                        bat 'docker build -f OrderService/Dockerfile -t %REGISTRY%/order-service:%IMAGE_TAG% -t %REGISTRY%/order-service:latest .'
                        bat 'docker build -f PaymentService/Dockerfile -t %REGISTRY%/payment-service:%IMAGE_TAG% -t %REGISTRY%/payment-service:latest .'
                        bat 'docker build -f InventoryService/Dockerfile -t %REGISTRY%/inventory-service:%IMAGE_TAG% -t %REGISTRY%/inventory-service:latest .'
                    }
                }

                // Runs only after all three images were built.
                stage('Push images') {
                    steps {
                        bat 'docker push %REGISTRY%/order-service:%IMAGE_TAG%'
                        bat 'docker push %REGISTRY%/order-service:latest'
                        bat 'docker push %REGISTRY%/payment-service:%IMAGE_TAG%'
                        bat 'docker push %REGISTRY%/payment-service:latest'
                        bat 'docker push %REGISTRY%/inventory-service:%IMAGE_TAG%'
                        bat 'docker push %REGISTRY%/inventory-service:latest'
                    }
                }

                // Runs only after all three images were pushed. Fails the build if a service does not become healthy.
                stage('Deploy to Kubernetes') {
                    steps {
                        // Jenkins runs under its own Windows account, which has no kubectl login of its own.
                        withCredentials([file(credentialsId: 'kubeconfig', variable: 'KUBECONFIG')]) {
                            bat 'powershell -NoProfile -ExecutionPolicy Bypass -File k8s\\deploy.ps1 -Tag %IMAGE_TAG%'
                        }
                    }
                }
            }
        }
    }
}

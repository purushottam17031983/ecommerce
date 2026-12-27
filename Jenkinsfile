// Builds and tests Microservices.sln (Order, Payment and Inventory services).
// Needs a Windows agent with the .NET 8 SDK (or later, plus the .NET 8 runtimes) on the PATH.
// Pull requests into main must pass this build before they can be merged.
// On main only, it then builds one Docker image per service and pushes it to the local registry on this PC
// (docker-compose.registry.yml). Those stages need Docker Desktop running in Linux-container mode.
pipeline {
    agent any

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
        stage('Docker images') {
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
            }
        }
    }
}

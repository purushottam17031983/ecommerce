// Builds and tests Microservices.sln (Order, Payment and Inventory services).
// Needs a Windows agent with the .NET 8 SDK (or later, plus the .NET 8 runtimes) on the PATH.
// Pull requests into main must pass this build before they can be merged.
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
    }
}

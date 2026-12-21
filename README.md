# SCM-4107

SCM-4107 is a .NET 10 microservices project for managing inventory-backed order transactions. It provides an OrderService API for creating, reading, updating, and deleting transactions, and an InventoryService that maintains stock quantities and exposes inventory operations over gRPC.

The project also demonstrates SOAP availability queries, JWT authentication, WebSocket transaction notifications, Docker Compose deployment, Kubernetes deployment, and a Jenkins pipeline.

## Assignment

- Assignment number: 4107
- Project: `SCM-4107`
- Namespace: `scm-4107`

## Initial Capacities and Business Limits

The values below are loaded from `assignment-config.json`.

| Resource ID | Initial quantity | Minimum quantity |
|---|---:|---:|
| `4107-R1` | 4127 | 2 |
| `4107-R2` | 4132 | 0 |
| `4107-R3` | 4137 | 0 |

Stock reservations and adjustments must keep each resource at or above its configured minimum. Reservations and adjustments use positive or signed quantities as enforced by the inventory service.

## Architecture

```mermaid
flowchart LR
    Client["REST / SOAP / WebSocket Client"]
    Order["OrderService\nREST, SOAP, WebSockets"]
    Inventory["InventoryService\ngRPC"]

    Client -->|"REST and SOAP HTTP"| Order
    Client -->|"WebSocket"| Order
    Order -->|"Inventory gRPC over HTTP/2"| Inventory
```

- **OrderService** owns transaction state and exposes REST, SOAP, and WebSocket endpoints.
- **InventoryService** owns inventory quantities and exposes an internal gRPC `Inventory` service.
- OrderService communicates with InventoryService through `GrpcInventoryClient` and the generated client from `InventoryService/Protos/inventory.proto`.
- Transaction data is held in memory. Inventory data is also held in memory and initialized from `assignment-config.json`.

## Technology Stack

- C# and .NET 10
- ASP.NET Core minimal APIs
- gRPC with Google.Protobuf
- JWT Bearer authentication
- SOAP 1.1 and WSDL
- ASP.NET Core WebSockets
- Docker and Docker Compose
- Kubernetes
- Jenkins on a Windows Docker Desktop agent
- xUnit, Microsoft.Asp.NETCore.Mvc.Testing, and Coverlet
- Python 3 for the local JWT generation utility

## Dependency Names and Versions

| Dependency | Version |
|---|---|
| .NET / ASP.NET Core | 10.0 |
| `Google.Protobuf` | 3.37.0 |
| `Grpc.AspNetCore` | 2.85.0 |
| `Grpc.Net.Client` | 2.85.0 |
| `Grpc.Core.Api` | 2.85.0 |
| `Grpc.Tools` | 2.86.0 |
| `Microsoft.AspNetCore.Authentication.JwtBearer` | 10.0.16 |
| `Microsoft.AspNetCore.Mvc.Testing` | 10.0.16 |
| `Microsoft.AspNetCore.OpenApi` | 10.0.16 |
| `Microsoft.Bcl.Cryptography` | 10.0.16 |
| `Microsoft.NET.Test.Sdk` | 17.14.1 |
| `Swashbuckle.AspNetCore` | 10.2.3 |
| `xunit` | 2.9.3 |
| `xunit.runner.visualstudio` | 3.1.4 |
| `coverlet.collector` | 6.0.4 |
| Python 3 | 3.x |

## Services and Communication

### REST API

The checked-in REST OpenAPI documents are [docs/openapi/order-service.openapi.json](docs/openapi/order-service.openapi.json) and [docs/openapi/inventory-service.openapi.json](docs/openapi/inventory-service.openapi.json). Runtime Swagger is available at `/swagger/v1/swagger.json` and Swagger UI at `/swagger` in Development mode.

#### OrderService

| Method | Route | Authentication | Request body | Success | Documented errors |
|---|---|---|---|---|---|
| `POST` | `/api/transactions` | Valid JWT; either role | `CreateTransactionRequest` | `201 Created` | `400`, `409`, `502`, `401` |
| `GET` | `/api/transactions/{id}` | Valid JWT; either role | None | `200 OK` | `404`, `401` |
| `PUT` | `/api/transactions/{id}` | Valid JWT; `Administrator` | `UpdateTransactionRequest` | `200 OK` | `400`, `404`, `409`, `502`, `401`, `403` |
| `DELETE` | `/api/transactions/{id}` | Valid JWT; `Administrator` | None | `204 No Content` | `404`, `409`, `502`, `401`, `403` |

Create request:

```json
{
  "resourceId": "4107-R1",
  "quantity": 1
}
```

Update request:

```json
{
  "quantity": 1
}
```

The exact create route is `POST /api/transactions`. The exact retrieve route is `GET /api/transactions/{id}`.

Validation and inventory failures use JSON `ApiError` responses containing `error` and `message` fields. An inventory outage or unavailable service is reported as `502`; insufficient stock or an inventory rejection is reported as `409`.

Representative successful response for `POST /api/transactions`:

```json
{
  "id": "00000000-0000-0000-0000-000000000000",
  "resourceId": "4107-R1",
  "quantity": 1,
  "createdAt": "2026-12-16T02:00:00+00:00",
  "updatedAt": "2026-12-16T02:00:00+00:00"
}
```

Relevant error examples use the JSON `ApiError` format:

**400 Bad Request**

```json
{"error":"validation_error","message":"ResourceId is required."}
```

**404 Not Found**

```json
{"error":"not_found","message":"Transaction not found."}
```

**409 Conflict**

```json
{"error":"inventory_error","message":"Insufficient stock"}
```

**502 Bad Gateway**

```json
{"error":"inventory_unavailable","message":"Inventory service unavailable"}
```

`401 Unauthorized` and `403 Forbidden` are returned by the authentication and authorization middleware; they do not use the custom `ApiError` JSON format.

#### InventoryService REST

InventoryService does not expose inventory REST operations. It only defines a development weather forecast demonstration endpoint:

| Method | Route | Authentication | Success |
|---|---|---|---|
| `GET` | `/weatherforecast` | Anonymous | `200 OK` |

### gRPC

InventoryService exposes the `inventory.Inventory` gRPC service from [InventoryService/Protos/inventory.proto](InventoryService/Protos/inventory.proto).

| RPC | Purpose | Request fields | Error behavior |
|---|---|---|---|
| `GetStock` | Retrieve available stock | `resourceId` | Returns gRPC `NotFound` for an unknown resource |
| `ReserveStock` | Reserve stock | `resourceId`, `quantity` | Returns a response with `success: false` for invalid resources, quantities, or insufficient stock |
| `AdjustStock` | Apply a signed quantity adjustment | `resourceId`, `quantity` | Returns a response with `success: false` for invalid resources, zero adjustments, or minimum violations |
| `ReleaseStock` | Release reserved stock | `resourceId`, `quantity`, `transactionId` | Rejects invalid input and duplicate releases |
| `ResetInventory` | Restore configured initial quantities | Empty request | Clears completed release tracking and restores inventory |

The local InventoryService gRPC port is `5118`. Docker Compose and Kubernetes expose it as an internal HTTP/2 service on port `8080`.

### SOAP

The OrderService SOAP availability endpoint is:

- WSDL: `GET /soap/availability?wsdl`
- Operation: `POST /soap/availability`
- SOAPAction: `urn:scm-4107:inventory:GetAvailability`
- Contract namespace: `urn:scm-4107:inventory`
- Static WSDL: [OrderService/Soap/Availability.wsdl](OrderService/Soap/Availability.wsdl)

The endpoint is anonymous and expects a SOAP 1.1 envelope containing `GetAvailability` and `ResourceId`. An example is provided in [OrderService/Soap/availability-request.xml](OrderService/Soap/availability-request.xml).

In Kubernetes, the OrderService Service is exposed as a NodePort on `30549`. SOAP routes are hosted by OrderService, so they are reachable through the same NodePort, for example `http://<node-address>:30549/soap/availability`. This is an architectural limitation if SOAP is required to remain internal: the current NodePort Service exposes OrderService, including SOAP, outside the cluster rather than isolating SOAP behind an internal-only listener or Service.

The included PowerShell client is [OrderService/Soap/invoke-soap.ps1](OrderService/Soap/invoke-soap.ps1). From the repository root:

```powershell
.\OrderService\Soap\invoke-soap.ps1
```

You can override the endpoint or resource ID:

```powershell
.\OrderService\Soap\invoke-soap.ps1 -Endpoint "http://localhost:5149/soap/availability" -ResourceId "4107-R1"
```

### WebSockets

The WebSocket endpoint is `ws://localhost:5149/ws/transactions`. The connection requires a valid JWT in the `Authorization: Bearer <token>` header. After connecting, send a text JSON subscription:

```json
{
  "type": "subscribe",
  "resourceId": "4107-R1"
}
```

Valid resource IDs are derived from `assignment-config.json`: `4107-R1`, `4107-R2`, and `4107-R3`.

Successful subscription responses have:

```json
{
  "type": "subscribed",
  "resourceId": "4107-R1"
}
```

Invalid subscriptions return an error response with `type: "error"` and a message.

The hub publishes JSON notifications for:

- `created`
- `updated`
- `cancelled`

End-to-end delivery of these notifications to a connected WebSocket client has not been verified.

The PowerShell subscription client is [OrderService/WebSockets/subscribe.ps1](OrderService/WebSockets/subscribe.ps1):

```powershell
.\OrderService\WebSockets\subscribe.ps1 -Token "<JWT>"
```

## Authentication and Authorization

OrderService uses JWT Bearer authentication with:

- HMAC SHA-256 signing
- JWT issuer validation
- JWT audience validation
- Lifetime validation
- The `role` claim as the role claim type

Roles:

- `User`: can create and retrieve transactions.
- `Administrator`: can create, retrieve, update, and delete transactions.

Missing or invalid JWTs return `401 Unauthorized`. An authenticated User attempting an Administrator-only operation receives `403 Forbidden`.

The project includes [generate-jwt.py](generate-jwt.py). Set the signing key in the current shell, without committing or printing it:

```powershell
$env:JWT_SIGNING_KEY = "<the key configured for OrderService>"
python .\generate-jwt.py user
```

Generate an Administrator token with:

```powershell
python .\generate-jwt.py admin
```

The script requires `JWT_SIGNING_KEY` and generates a token valid for one hour. It uses:

- Issuer: `scm-4107-order-service`
- Audience: `scm-4107-clients`
- Role: `User` or `Administrator`

Never place actual tokens or signing keys in source control or documentation.

## Prerequisites

- .NET SDK 10.0
- Python 3, only for `generate-jwt.py`
- Docker Desktop with Linux containers
- Docker Compose
- Kubernetes CLI (`kubectl`) for Kubernetes deployment
- Docker Desktop Kubernetes context for the included Jenkins and Kubernetes workflow
- A Jenkins agent labeled `windows-docker-desktop` for the provided Jenkins pipeline

## Running the Project

### Run with .NET

Start InventoryService in one terminal:

```powershell
dotnet run --project .\InventoryService\InventoryService.csproj --launch-profile http
```

Set the OrderService signing key and start it in another terminal:

```powershell
$env:Jwt__SigningKey = "<same signing key>"
$env:Jwt__Issuer = "scm-4107-order-service"
$env:Jwt__Audience = "scm-4107-clients"
dotnet run --project .\OrderService\OrderService.csproj --launch-profile http
```

The HTTP launch profiles use:

- InventoryService: `http://localhost:5118`
- OrderService: `http://localhost:5149`

`Jwt:Issuer` and `Jwt:Audience` have application defaults, while `Jwt:SigningKey` is mandatory.

### Run with Docker Compose

Set the signing key in the shell and start both services:

```powershell
$env:JWT_SIGNING_KEY = "<signing key>"
docker compose up --build
```

Compose exposes OrderService at `http://localhost:5149`. InventoryService is internal on port `8080` for the Docker network.

Stop the stack:

```powershell
docker compose down
```

Compose uses:

- `InventoryGrpc__Address=http://inventory:8080`
- `Kestrel__EndpointDefaults__Protocols=Http2`
- `Jwt__SigningKey=${JWT_SIGNING_KEY}`
- `Jwt__Issuer=scm-4107-order-service`
- `Jwt__Audience=scm-4107-clients`

### Deploy to Kubernetes

Build the images with the names used by the manifests:

```powershell
docker build --tag scm-4107-inventory:1.0.0 --file .\InventoryService\Dockerfile .
docker build --tag scm-4107-order:1.0.0 --file .\OrderService\Dockerfile .
```

Create the namespace and JWT Secret. The signing key must match the key used to generate tokens:

```powershell
kubectl apply -f .\k8s\namespace.yaml

$secureKey = Read-Host "Enter the JWT signing key" -AsSecureString
$jwtKey = [System.Net.NetworkCredential]::new("", $secureKey).Password
$keyBytes = [System.Text.Encoding]::UTF8.GetBytes($jwtKey)
$encodedKey = [Convert]::ToBase64String($keyBytes)
$secretDocument = @{
    apiVersion = "v1"
    kind = "Secret"
    metadata = @{
        name = "scm-4107-jwt"
        namespace = "scm-4107"
    }
    type = "Opaque"
    data = @{
        "signing-key" = $encodedKey
    }
}
$secretDocument | ConvertTo-Json -Depth 5 -Compress | kubectl apply -f -

$jwtKey = $null
$keyBytes = $null
$encodedKey = $null
$secureKey = $null
$secretDocument = $null
```

Enter the key interactively at the prompt. This method does not place the key in a command-line argument or environment variable and does not print it. It creates the Secret in Kubernetes through standard input.

Apply the workloads:

```powershell
kubectl apply -f .\k8s\inventory.yaml
kubectl apply -f .\k8s\order.yaml
```

The Kubernetes manifests create:

- Namespace `scm-4107`
- ClusterIP InventoryService on port `8080`
- NodePort OrderService on node port `30549`, forwarding to container port `8080`
- Secret key reference `scm-4107-jwt/signing-key`

For Docker Desktop Kubernetes, OrderService is commonly reachable through the NodePort at `http://localhost:30549`.
The manifests currently omit container health probes, CPU/memory requests and limits, and a pod security context.

## Jenkins CI/CD Pipeline

The pipeline is defined in [Jenkinsfile](Jenkinsfile). It uses a Windows agent labeled `windows-docker-desktop` and disables concurrent builds.

The Jenkins installation must provide Pipeline, Git/SCM, Credentials Binding, and the PowerShell plugin (`powershell` step). The pipeline also requires the `scm-4107-jwt-signing-key` Secret Text credential.

1. **Verify Docker Desktop**
   - Requires the `desktop-linux` Docker context.
   - Requires the `docker-desktop` Kubernetes context.
   - Waits for the Docker Desktop Kubernetes node to become ready.

2. **Build and test**
   - Restores `SCM-4107.slnx`.
   - Builds the solution in Release configuration.
   - Runs all solution tests in Release configuration.

3. **Build Docker images**
   - Builds `scm-4107-inventory:1.0.0`.
   - Builds `scm-4107-order:1.0.0`.

4. **Deploy to Kubernetes**
   - Reads the signing key from the Jenkins credential `scm-4107-jwt-signing-key`.
   - Applies the namespace.
   - Creates or updates the `scm-4107-jwt` Secret.
   - Applies and restarts InventoryService and OrderService.
   - Waits for deployments and pods to become ready.
   - Lists deployed pods.

### Latest verified Jenkins result

The latest successful Jenkins result is for commit `891fcf5084c115a41ec3a1dea811c854d7bcb4ce`.

- .NET restore and build succeeded with 0 warnings and 0 errors.
- The Jenkins test run passed 37 tests: 19 in InventoryService.Tests and 18 in OrderService.Tests.
- Both Docker images built successfully: `scm-4107-inventory:1.0.0` and `scm-4107-order:1.0.0`.
- Inventory and Order Kubernetes rollouts succeeded. The new pods reached Running and Ready (1/1), with 0 restarts.
- The NU1903 vulnerability warning did not appear in this run.

## Testing

Restore and run the complete solution test suite:

```powershell
dotnet test .\SCM-4107.slnx
```

Run each test project separately:

```powershell
dotnet test .\InventoryService.Tests\InventoryService.Tests.csproj
dotnet test .\OrderService.Tests\OrderService.Tests.csproj
```

### Jenkins test result at `891fcf5`

- InventoryService.Tests: 19 passed.
- OrderService.Tests: 18 passed.
- Total: 37 passed.

### Separate local audit (2026-12-20)

- InventoryService.Tests: 19 passed.
- OrderService.Tests: 19 passed.
- Total: 38 passed.

This local audit covered the working tree, including an additional uncommitted OrderService test. It is not the Jenkins test result above.

Test coverage includes:

### InventoryService.Tests

- Initial stock quantities and minimum-stock constraints
- Reserve, adjust, and release behavior
- Signed adjustments, overflow, invalid quantities, and zero adjustments
- Duplicate releases and missing transaction IDs
- Reset behavior
- gRPC GetStock, ReserveStock, AdjustStock, ReleaseStock, and ResetInventory responses

### OrderService.Tests

- In-memory transaction create, retrieve, update, and delete behavior
- REST API validation and status codes
- JWT success, missing-token, invalid-token, expired-token, signature, issuer, and audience behavior
- User versus Administrator permissions
- SOAP availability and WSDL serving
- WebSocket authentication, subscriptions, and invalid subscriptions. End-to-end notification delivery was not verified.

## Test Clients

| Protocol | Existing test client/evidence |
|---|---|
| REST | xUnit API tests plus the `.http` files for local HTTP requests |
| gRPC | `OrderService/Services/GrpcInventoryClient.cs` uses the generated client from the `.proto` contract; REST transaction operations exercise service-to-service calls |
| SOAP | `OrderService/Soap/invoke-soap.ps1` and SOAP xUnit tests |
| WebSocket | `OrderService/WebSockets/subscribe.ps1` and WebSocket xUnit tests |

## Project Structure

```text
SCM-4107/
├── SCM-4107.slnx
├── Jenkinsfile
├── docker-compose.yml
├── assignment-config.json
├── generate-jwt.py
├── InventoryService/
│   ├── Dockerfile
│   ├── InventoryService.csproj
│   ├── Program.cs
│   ├── Data/
│   ├── Protos/
│   │   └── inventory.proto
│   └── Services/
├── InventoryService.Tests/
│   ├── InventoryService.Tests.csproj
│   ├── InventoryGrpcServiceTests.cs
│   └── InventoryStoreTests.cs
├── OrderService/
│   ├── Dockerfile
│   ├── OrderService.csproj
│   ├── Program.cs
│   ├── Models/
│   ├── Services/
│   ├── Soap/
│   │   ├── Availability.wsdl
│   │   ├── availability-request.xml
│   │   └── invoke-soap.ps1
│   └── WebSockets/
│       ├── subscribe.ps1
│       ├── TransactionWebSocketEndpoint.cs
│       └── WebSocketHub.cs
├── OrderService.Tests/
│   ├── OrderService.Tests.csproj
│   ├── JwtAuthorizationTests.cs
│   ├── SoapAvailabilityTests.cs
│   ├── TransactionApiTests.cs
│   ├── TransactionStoreTests.cs
│   └── WebSocketNotificationTests.cs
├── k8s/
    ├── namespace.yaml
    ├── inventory.yaml
    └── order.yaml
├── docs/openapi/
│   ├── order-service.openapi.json
│   └── inventory-service.openapi.json
└── evidence/
    ├── README.md
    ├── api/
    │   └── api-probes.log
    ├── deployment/
    │   ├── docker-compose-status.log
    │   └── kubernetes-status.log
    ├── jenkins/
    │   └── jenkins-evidence.log
    ├── protocols/
    │   └── protocol-probes.log
    ├── security/
    │   └── jwt-probes.log
    └── tests/
        └── final-audit-results-20261220-152116.log
```

## Sources of External Code

- No third-party source code was copied into the application implementation.
- NuGet packages, versions, and transitive dependencies are declared in the project and test `.csproj` files.
- Generated gRPC client/server classes are produced by `Grpc.Tools` from [InventoryService/Protos/inventory.proto](InventoryService/Protos/inventory.proto).
- Official framework documentation used for implementation and configuration: https://learn.microsoft.com/aspnet/core/
- Official gRPC documentation: https://learn.microsoft.com/aspnet/core/grpc/
- Official Docker documentation: https://docs.docker.com/
- Official Kubernetes documentation: https://kubernetes.io/docs/
- Official Jenkins documentation: https://www.jenkins.io/doc/

## Important Notes

- Transaction and inventory state is in memory. Restarting either service may reset its state.
- The InventoryService gRPC reset operation restores quantities from `assignment-config.json`.
- The default `4107-R1` stock quantity has a configured minimum of `2`; other resource minimum quantities default to `0`.
- SOAP availability and WSDL routes do not require JWT authentication.
- REST transaction routes, SOAP routes, and WebSocket routes are hosted by OrderService.
- `Jwt:SigningKey` is mandatory for OrderService; it has no default value in source configuration.
- Kubernetes deployment expects a pre-created Docker image in the local Docker context and a Secret named `scm-4107-jwt`.
- The repository does not include a Helm chart or a database-backed persistence layer.

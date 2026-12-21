# Submission Evidence

This directory contains dated audit records and summaries. Original historical command outputs are retained; summary notes identify newer results without presenting them as raw logs. No screenshots were available in the repository or workspace, and none were created or fabricated.

## Evidence files and scope

- `api/api-probes.log` - dated REST, Swagger/OpenAPI, SOAP WSDL, validation, and transaction-lifecycle probes. These are historical runtime checks, not output from the latest Jenkins run.
- `security/jwt-probes.log` - dated authentication and authorization checks, including missing/invalid-token and role outcomes. No credentials or tokens are stored. This is historical local/Kubernetes evidence.
- `protocols/protocol-probes.log` - dated gRPC-backed service communication, SOAP operations, and WebSocket connection/subscription checks. The notification-delivery statement in the historical log is explicitly qualified there; end-to-end WebSocket notification delivery is not verified for this submission.
- `deployment/docker-compose-status.log` - historical Compose configuration/build and isolated runtime observations. It includes the earlier SDK image failure; it is not evidence that the latest Jenkins run deployed with Compose.
- `deployment/kubernetes-status.log` - historical cluster, pod, service, and endpoint observations. Earlier restart counts and connectivity observations are time-specific and are not the latest rollout result.
- `jenkins/jenkins-evidence.log` - older local Jenkins access/build observations plus a clearly labeled summary of the latest successful run. The latest summary is transcribed from user-provided verified results, not raw console output.
- `tests/final-audit-results-20261220-152116.log` - raw local restore, Release build/test, vulnerability-scan, and diff-check output. It records 38 local tests and is not the 37-test Jenkins run.

Supporting files outside this directory:

- `../docs/openapi/order-service.openapi.json` and `../docs/openapi/inventory-service.openapi.json` - checked-in OpenAPI exports.
- `../generate-jwt.py` - local JWT generator.
- `../Jenkinsfile`, `../docker-compose.yml`, and `../k8s/` - pipeline and deployment configuration, not runtime evidence.

## Latest verified Jenkins result

The latest successful Jenkins result is for commit `891fcf5084c115a41ec3a1dea811c854d7bcb4ce`: restore/build succeeded with 0 warnings and 0 errors; 37 tests passed (19 InventoryService.Tests and 18 OrderService.Tests); both `1.0.0` Docker images built; both Kubernetes rollouts succeeded, with new pods Running and Ready 1/1 and 0 restarts. The NU1903 warning did not appear.

This latest result is summarized in `jenkins/jenkins-evidence.log`. A raw console transcript for that run is not available in this workspace. The 38-test local audit is recorded separately in the test log.

#!/usr/bin/env bash
#
# Build the BankConnect images (ACR Tasks, Podman, or Docker) and deploy them to
# Azure Container Apps.
#
# The script is idempotent: it creates the resource group, Azure Container Registry,
# user-assigned pull identity, Container Apps environment, seeder job, and the API
# container app when missing, then updates the existing resources on later runs.
#
# Configure it with environment variables or by copying scripts/deploy.env.example to
# scripts/deploy.env (ignored by git). Values are documented in that example file.
#
# Usage:
#   ./scripts/deploy-azure-container-apps.sh [--skip-build] [--skip-seed] [--podman|--docker]
#
#   --skip-build  Reuse the images already tagged with AZ_IMAGE_TAG in the ACR.
#   --skip-seed   Do not create/run the seeder Container Apps job.
#   --podman      Build and push the images locally with Podman (BUILD_ENGINE=podman).
#   --docker      Build and push the images locally with Docker (BUILD_ENGINE=docker).
#
# By default the images are built in Azure with ACR Tasks. Set BUILD_ENGINE=podman or
# pass --podman to build locally instead; the script then logs in to the ACR with a
# short-lived AAD token and pushes both images.
#
# Prerequisites:
#   - Azure CLI logged in (`az login`) and permission to create the resources below.
#   - The target database exists and allows the Container Apps environment to connect.
#     For Azure SQL, enable "Allow Azure services and resources to access this server"
#     or add the environment's outbound IPs to the firewall.
#   - The Azure Service Bus queue named by SERVICE_BUS_QUEUE_NAME already exists when
#     messaging stubs are disabled.
#
set -Eeuo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$REPO_ROOT"

log() { printf '\n==> %s\n' "$*"; }
die() { printf 'error: %s\n' "$*" >&2; exit 1; }

usage() {
  sed -n '3,/^set -Eeuo/p' "$0" | sed '$d' | sed 's/^# \{0,1\}//'
}

ENV_FILE="${DEPLOY_ENV_FILE:-$REPO_ROOT/scripts/deploy.env}"
if [[ -f "$ENV_FILE" ]]; then
  # shellcheck disable=SC1090
  source "$ENV_FILE"
fi

SKIP_BUILD="${SKIP_BUILD:-false}"
SKIP_SEED="${SKIP_SEED:-false}"
BUILD_ENGINE="${BUILD_ENGINE:-acr}"

for arg in "$@"; do
  case "$arg" in
    --skip-build) SKIP_BUILD=true ;;
    --skip-seed) SKIP_SEED=true ;;
    --podman) BUILD_ENGINE=podman ;;
    --docker) BUILD_ENGINE=docker ;;
    -h|--help) usage; exit 0 ;;
    *) die "Unknown argument '$arg'. Use --help for usage." ;;
  esac
done

AZ_RESOURCE_GROUP="${AZ_RESOURCE_GROUP:-bankconnect-rg}"
AZ_LOCATION="${AZ_LOCATION:-westeurope}"
AZ_ACR_NAME="${AZ_ACR_NAME:-bankconnectacr}"
AZ_CONTAINERAPP_ENV="${AZ_CONTAINERAPP_ENV:-bankconnect-env}"
AZ_CONTAINERAPP_NAME="${AZ_CONTAINERAPP_NAME:-bankconnect-api}"
AZ_SEEDER_JOB_NAME="${AZ_SEEDER_JOB_NAME:-bankconnect-seeder}"
AZ_ACR_PULL_IDENTITY_NAME="${AZ_ACR_PULL_IDENTITY_NAME:-bankconnect-acr-pull}"
AZ_IMAGE_TAG="${AZ_IMAGE_TAG:-$(git -C "$REPO_ROOT" rev-parse --short HEAD 2>/dev/null || echo local)-$(date -u +%Y%m%d%H%M%S)}"

API_REPO="bankconnect-api"
SEEDER_REPO="bankconnect-seeder"
API_TARGET_PORT="${API_TARGET_PORT:-5080}"
API_CPU="${API_CPU:-0.5}"
API_MEMORY="${API_MEMORY:-1.0Gi}"
API_MIN_REPLICAS="${API_MIN_REPLICAS:-1}"
API_MAX_REPLICAS="${API_MAX_REPLICAS:-3}"
SEEDER_CPU="${SEEDER_CPU:-0.5}"
SEEDER_MEMORY="${SEEDER_MEMORY:-1.0Gi}"
SEED_TIMEOUT_SECONDS="${SEED_TIMEOUT_SECONDS:-900}"

DATA_USE_IN_MEMORY_STUBS="${DATA_USE_IN_MEMORY_STUBS:-false}"
DATABASE_PROVIDER="${DATABASE_PROVIDER:-SqlServer}"
MESSAGING_USE_IN_MEMORY_STUBS="${MESSAGING_USE_IN_MEMORY_STUBS:-$DATA_USE_IN_MEMORY_STUBS}"
SERVICE_BUS_QUEUE_NAME="${SERVICE_BUS_QUEUE_NAME:-transfer-requests}"
JWT_SIGNING_KEY="${JWT_SIGNING_KEY:-${Auth__Jwt__SigningKey:-}}"
CONNECTION_STRING="${CONNECTION_STRING:-${ConnectionStrings__DefaultConnection:-}}"
SERVICE_BUS_CONNECTION_STRING="${SERVICE_BUS_CONNECTION_STRING:-${ServiceBus__ConnectionString:-}}"
SEED_DATABASE="${SEED_DATABASE:-true}"
VITE_SOAP_BASE_URL="${VITE_SOAP_BASE_URL:-/}"

case "${DATA_USE_IN_MEMORY_STUBS,,}" in
  true|false) DATA_USE_IN_MEMORY_STUBS="${DATA_USE_IN_MEMORY_STUBS,,}" ;;
  *) die "DATA_USE_IN_MEMORY_STUBS must be 'true' or 'false'." ;;
esac

case "${MESSAGING_USE_IN_MEMORY_STUBS,,}" in
  true|false) MESSAGING_USE_IN_MEMORY_STUBS="${MESSAGING_USE_IN_MEMORY_STUBS,,}" ;;
  *) die "MESSAGING_USE_IN_MEMORY_STUBS must be 'true' or 'false'." ;;
esac

case "${SEED_DATABASE,,}" in
  true|false) SEED_DATABASE="${SEED_DATABASE,,}" ;;
  *) die "SEED_DATABASE must be 'true' or 'false'." ;;
esac

case "$DATABASE_PROVIDER" in
  MariaDb|SqlServer) ;;
  *) die "DATABASE_PROVIDER must be 'MariaDb' or 'SqlServer'." ;;
esac

case "${BUILD_ENGINE,,}" in
  acr|podman|docker) BUILD_ENGINE="${BUILD_ENGINE,,}" ;;
  *) die "BUILD_ENGINE must be 'acr', 'podman', or 'docker'." ;;
esac

[[ -n "$JWT_SIGNING_KEY" ]] || die "JWT_SIGNING_KEY is required. Generate one with: openssl rand -base64 48"
jwt_bytes="$(printf '%s' "$JWT_SIGNING_KEY" | wc -c | tr -d '[:space:]')"
(( jwt_bytes >= 32 )) || die "JWT_SIGNING_KEY must be at least 32 bytes (got $jwt_bytes)."

if [[ "$DATA_USE_IN_MEMORY_STUBS" == "false" ]]; then
  [[ -n "$CONNECTION_STRING" ]] || die "CONNECTION_STRING is required when DATA_USE_IN_MEMORY_STUBS=false."
  [[ "$CONNECTION_STRING" != PLACEHOLDER_* ]] || die "CONNECTION_STRING still contains a PLACEHOLDER_ value."
fi

if [[ "$MESSAGING_USE_IN_MEMORY_STUBS" == "false" ]]; then
  [[ -n "$SERVICE_BUS_CONNECTION_STRING" ]] || die "SERVICE_BUS_CONNECTION_STRING is required when MESSAGING_USE_IN_MEMORY_STUBS=false."
  [[ "$SERVICE_BUS_CONNECTION_STRING" != PLACEHOLDER_* ]] || die "SERVICE_BUS_CONNECTION_STRING still contains a PLACEHOLDER_ value."
fi

if [[ "$DATA_USE_IN_MEMORY_STUBS" == "true" && "$MESSAGING_USE_IN_MEMORY_STUBS" == "false" ]]; then
  die "DATA_USE_IN_MEMORY_STUBS=true cannot be combined with MESSAGING_USE_IN_MEMORY_STUBS=false."
fi

command -v az >/dev/null 2>&1 || die "Azure CLI ('az') was not found on PATH."
az account show --only-show-errors >/dev/null 2>&1 || die "Not logged in to Azure. Run: az login"
if [[ -n "${AZ_SUBSCRIPTION_ID:-}" ]]; then
  az account set --subscription "$AZ_SUBSCRIPTION_ID" --only-show-errors
fi

ensure_provider() {
  local namespace="$1" state
  state="$(az provider show --namespace "$namespace" --query registrationState -o tsv --only-show-errors 2>/dev/null || true)"
  if [[ "$state" != "Registered" ]]; then
    log "Registering resource provider $namespace"
    az provider register --namespace "$namespace" --wait --only-show-errors >/dev/null
  fi
}

ensure_provider Microsoft.App
ensure_provider Microsoft.ContainerRegistry
ensure_provider Microsoft.ManagedIdentity
ensure_provider Microsoft.OperationalInsights

if az group show --name "$AZ_RESOURCE_GROUP" --only-show-errors >/dev/null 2>&1; then
  rg_location="$(az group show --name "$AZ_RESOURCE_GROUP" --query location -o tsv --only-show-errors)"
  log "Using existing resource group $AZ_RESOURCE_GROUP (group location: ${rg_location:-unknown}); deploying resources to $AZ_LOCATION"
else
  log "Creating resource group $AZ_RESOURCE_GROUP ($AZ_LOCATION)"
  az group create \
    --name "$AZ_RESOURCE_GROUP" \
    --location "$AZ_LOCATION" \
    --only-show-errors >/dev/null
fi

if az acr show --name "$AZ_ACR_NAME" --resource-group "$AZ_RESOURCE_GROUP" --only-show-errors >/dev/null 2>&1; then
  log "Using existing container registry $AZ_ACR_NAME"
else
  available="$(az acr check-name --name "$AZ_ACR_NAME" --query nameAvailable -o tsv --only-show-errors 2>/dev/null || true)"
  if [[ "$available" != "true" ]]; then
    die "ACR name '$AZ_ACR_NAME' is not available. Set AZ_ACR_NAME to a globally unique registry name."
  fi
  log "Creating container registry $AZ_ACR_NAME"
  az acr create \
    --name "$AZ_ACR_NAME" \
    --resource-group "$AZ_RESOURCE_GROUP" \
    --location "$AZ_LOCATION" \
    --sku Basic \
    --admin-enabled false \
    --only-show-errors >/dev/null
fi

ACR_SERVER="$(az acr show --name "$AZ_ACR_NAME" --resource-group "$AZ_RESOURCE_GROUP" --query loginServer -o tsv --only-show-errors)"
ACR_ID="$(az acr show --name "$AZ_ACR_NAME" --resource-group "$AZ_RESOURCE_GROUP" --query id -o tsv --only-show-errors)"
[[ -n "$ACR_SERVER" ]] || die "Could not read the ACR login server."

if az identity show --name "$AZ_ACR_PULL_IDENTITY_NAME" --resource-group "$AZ_RESOURCE_GROUP" --only-show-errors >/dev/null 2>&1; then
  log "Using existing managed identity $AZ_ACR_PULL_IDENTITY_NAME"
else
  log "Creating managed identity $AZ_ACR_PULL_IDENTITY_NAME"
  az identity create \
    --name "$AZ_ACR_PULL_IDENTITY_NAME" \
    --resource-group "$AZ_RESOURCE_GROUP" \
    --location "$AZ_LOCATION" \
    --only-show-errors >/dev/null
fi

IDENTITY_ID="$(az identity show --name "$AZ_ACR_PULL_IDENTITY_NAME" --resource-group "$AZ_RESOURCE_GROUP" --query id -o tsv --only-show-errors)"
IDENTITY_PRINCIPAL_ID="$(az identity show --name "$AZ_ACR_PULL_IDENTITY_NAME" --resource-group "$AZ_RESOURCE_GROUP" --query principalId -o tsv --only-show-errors)"

existing_role="$(az role assignment list \
  --assignee "$IDENTITY_PRINCIPAL_ID" \
  --scope "$ACR_ID" \
  --query "[?roleDefinitionName=='AcrPull'].id" \
  -o tsv --only-show-errors 2>/dev/null || true)"
if [[ -z "$existing_role" ]]; then
  log "Granting AcrPull on $AZ_ACR_NAME to $AZ_ACR_PULL_IDENTITY_NAME"
  az role assignment create \
    --assignee-object-id "$IDENTITY_PRINCIPAL_ID" \
    --assignee-principal-type ServicePrincipal \
    --role AcrPull \
    --scope "$ACR_ID" \
    --only-show-errors >/dev/null
fi

env_state="$(az containerapp env show \
  --name "$AZ_CONTAINERAPP_ENV" \
  --resource-group "$AZ_RESOURCE_GROUP" \
  --query properties.provisioningState \
  -o tsv --only-show-errors 2>/dev/null || true)"
if [[ "$env_state" == "Succeeded" ]]; then
  log "Using existing Container Apps environment $AZ_CONTAINERAPP_ENV"
else
  if [[ -n "$env_state" ]]; then
    log "Container Apps environment $AZ_CONTAINERAPP_ENV is $env_state; deleting it"
    az containerapp env delete \
      --name "$AZ_CONTAINERAPP_ENV" \
      --resource-group "$AZ_RESOURCE_GROUP" \
      --yes --only-show-errors >/dev/null 2>&1 || true
    for _ in {1..60}; do
      az containerapp env show \
        --name "$AZ_CONTAINERAPP_ENV" \
        --resource-group "$AZ_RESOURCE_GROUP" \
        --only-show-errors >/dev/null 2>&1 || break
      sleep 5
    done
    if az containerapp env show \
      --name "$AZ_CONTAINERAPP_ENV" \
      --resource-group "$AZ_RESOURCE_GROUP" \
      --only-show-errors >/dev/null 2>&1; then
      die "Timed out waiting for $AZ_CONTAINERAPP_ENV to be deleted. Delete it manually and re-run."
    fi
  fi
  log "Creating Container Apps environment $AZ_CONTAINERAPP_ENV"
  az containerapp env create \
    --name "$AZ_CONTAINERAPP_ENV" \
    --resource-group "$AZ_RESOURCE_GROUP" \
    --location "$AZ_LOCATION" \
    --logs-destination none \
    --only-show-errors >/dev/null
  env_state="$(az containerapp env show \
    --name "$AZ_CONTAINERAPP_ENV" \
    --resource-group "$AZ_RESOURCE_GROUP" \
    --query properties.provisioningState \
    -o tsv --only-show-errors 2>/dev/null || true)"
  if [[ "$env_state" != "Succeeded" ]]; then
    die "Container Apps environment $AZ_CONTAINERAPP_ENV did not provision (state: ${env_state:-unknown}). Check 'az containerapp env show -g $AZ_RESOURCE_GROUP -n $AZ_CONTAINERAPP_ENV' and re-run."
  fi
fi

API_IMAGE="$ACR_SERVER/$API_REPO:$AZ_IMAGE_TAG"
SEEDER_IMAGE="$ACR_SERVER/$SEEDER_REPO:$AZ_IMAGE_TAG"

if [[ "$SKIP_BUILD" == "true" ]]; then
  for repo in "$API_REPO" "$SEEDER_REPO"; do
    exists="$(az acr repository show-tags \
      --name "$AZ_ACR_NAME" \
      --repository "$repo" \
      --query "contains(@, '$AZ_IMAGE_TAG')" \
      -o tsv --only-show-errors 2>/dev/null || true)"
    [[ "$exists" == "true" ]] || die "Image $repo:$AZ_IMAGE_TAG was not found in $AZ_ACR_NAME. Re-run without --skip-build."
  done
  log "Skipping image build; using images tagged $AZ_IMAGE_TAG"
else
  if [[ "$BUILD_ENGINE" == "acr" ]]; then
    log "Building API image $API_IMAGE with ACR Tasks"
    az acr build \
      --registry "$AZ_ACR_NAME" \
      --image "$API_REPO:$AZ_IMAGE_TAG" \
      --file Dockerfile \
      --target runtime \
      --platform linux/amd64 \
      --build-arg "VITE_SOAP_BASE_URL=$VITE_SOAP_BASE_URL" \
      "$REPO_ROOT"

    log "Building seeder image $SEEDER_IMAGE with ACR Tasks"
    az acr build \
      --registry "$AZ_ACR_NAME" \
      --image "$SEEDER_REPO:$AZ_IMAGE_TAG" \
      --file Dockerfile \
      --target seeder \
      --platform linux/amd64 \
      "$REPO_ROOT"
  else
    command -v "$BUILD_ENGINE" >/dev/null 2>&1 || die "'$BUILD_ENGINE' was not found on PATH. Install it or use BUILD_ENGINE=acr."

    log "Logging in to $ACR_SERVER with a short-lived AAD token for $BUILD_ENGINE"
    acr_token="$(az acr login --name "$AZ_ACR_NAME" --expose-token --query accessToken -o tsv --only-show-errors)" \
      || die "Could not get an ACR access token."
    [[ -n "$acr_token" ]] || die "Could not get an ACR access token."
    printf '%s' "$acr_token" | "$BUILD_ENGINE" login "$ACR_SERVER" \
      --username 00000000-0000-0000-0000-000000000000 \
      --password-stdin

    log "Building API image $API_IMAGE with $BUILD_ENGINE"
    "$BUILD_ENGINE" build \
      --platform linux/amd64 \
      --file Dockerfile \
      --target runtime \
      --build-arg "VITE_SOAP_BASE_URL=$VITE_SOAP_BASE_URL" \
      --tag "$API_IMAGE" \
      "$REPO_ROOT"

    log "Building seeder image $SEEDER_IMAGE with $BUILD_ENGINE"
    "$BUILD_ENGINE" build \
      --platform linux/amd64 \
      --file Dockerfile \
      --target seeder \
      --tag "$SEEDER_IMAGE" \
      "$REPO_ROOT"

    log "Pushing images to $ACR_SERVER"
    "$BUILD_ENGINE" push "$API_IMAGE"
    "$BUILD_ENGINE" push "$SEEDER_IMAGE"
    "$BUILD_ENGINE" logout "$ACR_SERVER" >/dev/null 2>&1 || true
  fi
fi

API_SECRETS=("jwt-signing-key=$JWT_SIGNING_KEY")
API_ENV=(
  "ASPNETCORE_ENVIRONMENT=Production"
  "Data__UseInMemoryStubs=$DATA_USE_IN_MEMORY_STUBS"
  "Data__Provider=$DATABASE_PROVIDER"
  "Messaging__UseInMemoryStubs=$MESSAGING_USE_IN_MEMORY_STUBS"
  "ServiceBus__TransferQueueName=$SERVICE_BUS_QUEUE_NAME"
  "Auth__Jwt__SigningKey=secretref:jwt-signing-key"
)

if [[ "$DATA_USE_IN_MEMORY_STUBS" == "false" ]]; then
  API_SECRETS+=("db-connection=$CONNECTION_STRING")
  API_ENV+=("ConnectionStrings__DefaultConnection=secretref:db-connection")
fi

if [[ "$MESSAGING_USE_IN_MEMORY_STUBS" == "false" ]]; then
  API_SECRETS+=("sb-connection=$SERVICE_BUS_CONNECTION_STRING")
  API_ENV+=("ServiceBus__ConnectionString=secretref:sb-connection")
fi

if [[ "$SKIP_SEED" == "true" || "$SEED_DATABASE" != "true" || "$DATA_USE_IN_MEMORY_STUBS" == "true" ]]; then
  if [[ "$SKIP_SEED" == "true" ]]; then
    log "Skipping the seeder job by request; the database schema must already be current."
  elif [[ "$DATA_USE_IN_MEMORY_STUBS" == "true" ]]; then
    log "Data stubs enabled; skipping the seeder job."
  else
    log "SEED_DATABASE=false; skipping the seeder job. The database schema must already be current."
  fi
else
  JOB_SECRETS=("db-connection=$CONNECTION_STRING")
  JOB_ENV=(
    "Data__Provider=$DATABASE_PROVIDER"
    "ConnectionStrings__DefaultConnection=secretref:db-connection"
  )

  if az containerapp job show --name "$AZ_SEEDER_JOB_NAME" --resource-group "$AZ_RESOURCE_GROUP" --only-show-errors >/dev/null 2>&1; then
    log "Updating seeder job $AZ_SEEDER_JOB_NAME"
    az containerapp job identity assign \
      --name "$AZ_SEEDER_JOB_NAME" \
      --resource-group "$AZ_RESOURCE_GROUP" \
      --user-assigned "$IDENTITY_ID" \
      --only-show-errors >/dev/null 2>&1 || true
    az containerapp job secret set \
      --name "$AZ_SEEDER_JOB_NAME" \
      --resource-group "$AZ_RESOURCE_GROUP" \
      --secrets "${JOB_SECRETS[@]}" \
      --only-show-errors >/dev/null
    az containerapp job registry set \
      --name "$AZ_SEEDER_JOB_NAME" \
      --resource-group "$AZ_RESOURCE_GROUP" \
      --server "$ACR_SERVER" \
      --identity "$IDENTITY_ID" \
      --only-show-errors >/dev/null
    az containerapp job update \
      --name "$AZ_SEEDER_JOB_NAME" \
      --resource-group "$AZ_RESOURCE_GROUP" \
      --image "$SEEDER_IMAGE" \
      --set-env-vars "${JOB_ENV[@]}" \
      --replica-timeout "$SEED_TIMEOUT_SECONDS" \
      --cpu "$SEEDER_CPU" \
      --memory "$SEEDER_MEMORY" \
      --only-show-errors >/dev/null
  else
    log "Creating seeder job $AZ_SEEDER_JOB_NAME"
    az containerapp job create \
      --name "$AZ_SEEDER_JOB_NAME" \
      --resource-group "$AZ_RESOURCE_GROUP" \
      --environment "$AZ_CONTAINERAPP_ENV" \
      --trigger-type Manual \
      --replica-timeout "$SEED_TIMEOUT_SECONDS" \
      --replica-retry-limit 1 \
      --parallelism 1 \
      --image "$SEEDER_IMAGE" \
      --cpu "$SEEDER_CPU" \
      --memory "$SEEDER_MEMORY" \
      --mi-user-assigned "$IDENTITY_ID" \
      --registry-server "$ACR_SERVER" \
      --registry-identity "$IDENTITY_ID" \
      --secrets "${JOB_SECRETS[@]}" \
      --env-vars "${JOB_ENV[@]}" \
      --only-show-errors >/dev/null
  fi

  log "Starting seeder job execution"
  execution_name="$(az containerapp job start \
    --name "$AZ_SEEDER_JOB_NAME" \
    --resource-group "$AZ_RESOURCE_GROUP" \
    --query name \
    -o tsv --only-show-errors)" || die "Failed to start seeder job $AZ_SEEDER_JOB_NAME."

  if [[ -z "$execution_name" ]]; then
    execution_name="$(az containerapp job execution list \
      --name "$AZ_SEEDER_JOB_NAME" \
      --resource-group "$AZ_RESOURCE_GROUP" \
      --query "[0].name" \
      -o tsv --only-show-errors 2>/dev/null || true)"
  fi
  [[ -n "$execution_name" ]] || die "Could not determine the seeder execution name."

  log "Waiting for seeder execution $execution_name (timeout ${SEED_TIMEOUT_SECONDS}s)"
  seed_done=false
  seed_deadline=$((SECONDS + SEED_TIMEOUT_SECONDS + 60))
  while (( SECONDS < seed_deadline )); do
    status="$(az containerapp job execution show \
      --name "$AZ_SEEDER_JOB_NAME" \
      --resource-group "$AZ_RESOURCE_GROUP" \
      --job-execution-name "$execution_name" \
      --query "properties.status" \
      -o tsv --only-show-errors 2>/dev/null || true)"
    case "${status,,}" in
      succeeded)
        seed_done=true
        break
        ;;
      failed|degraded|canceled|cancelled|stopped)
        die "Seeder execution $execution_name finished with status '$status'."
        ;;
      *)
        printf '.'
        sleep 10
        ;;
    esac
  done
  [[ "$seed_done" == "true" ]] || die "Timed out waiting for seeder execution $execution_name."
  log "Seeder finished successfully"
fi

if az containerapp show --name "$AZ_CONTAINERAPP_NAME" --resource-group "$AZ_RESOURCE_GROUP" --only-show-errors >/dev/null 2>&1; then
  log "Updating container app $AZ_CONTAINERAPP_NAME"
  az containerapp identity assign \
    --name "$AZ_CONTAINERAPP_NAME" \
    --resource-group "$AZ_RESOURCE_GROUP" \
    --user-assigned "$IDENTITY_ID" \
    --only-show-errors >/dev/null 2>&1 || true
  az containerapp secret set \
    --name "$AZ_CONTAINERAPP_NAME" \
    --resource-group "$AZ_RESOURCE_GROUP" \
    --secrets "${API_SECRETS[@]}" \
    --only-show-errors >/dev/null
  az containerapp registry set \
    --name "$AZ_CONTAINERAPP_NAME" \
    --resource-group "$AZ_RESOURCE_GROUP" \
    --server "$ACR_SERVER" \
    --identity "$IDENTITY_ID" \
    --only-show-errors >/dev/null
  az containerapp ingress update \
    --name "$AZ_CONTAINERAPP_NAME" \
    --resource-group "$AZ_RESOURCE_GROUP" \
    --target-port "$API_TARGET_PORT" \
    --transport http \
    --type external \
    --only-show-errors >/dev/null
  az containerapp update \
    --name "$AZ_CONTAINERAPP_NAME" \
    --resource-group "$AZ_RESOURCE_GROUP" \
    --image "$API_IMAGE" \
    --set-env-vars "${API_ENV[@]}" \
    --cpu "$API_CPU" \
    --memory "$API_MEMORY" \
    --min-replicas "$API_MIN_REPLICAS" \
    --max-replicas "$API_MAX_REPLICAS" \
    --only-show-errors >/dev/null
else
  log "Creating container app $AZ_CONTAINERAPP_NAME"
  az containerapp create \
    --name "$AZ_CONTAINERAPP_NAME" \
    --resource-group "$AZ_RESOURCE_GROUP" \
    --environment "$AZ_CONTAINERAPP_ENV" \
    --image "$API_IMAGE" \
    --ingress external \
    --target-port "$API_TARGET_PORT" \
    --transport http \
    --cpu "$API_CPU" \
    --memory "$API_MEMORY" \
    --min-replicas "$API_MIN_REPLICAS" \
    --max-replicas "$API_MAX_REPLICAS" \
    --user-assigned "$IDENTITY_ID" \
    --registry-server "$ACR_SERVER" \
    --registry-identity "$IDENTITY_ID" \
    --secrets "${API_SECRETS[@]}" \
    --env-vars "${API_ENV[@]}" \
    --tags project=bankconnect \
    --only-show-errors >/dev/null
fi

FQDN="$(az containerapp show \
  --name "$AZ_CONTAINERAPP_NAME" \
  --resource-group "$AZ_RESOURCE_GROUP" \
  --query "properties.configuration.ingress.fqdn" \
  -o tsv --only-show-errors)"
[[ -n "$FQDN" ]] || die "Deployment finished but the container app FQDN could not be read."

log "Deployment complete"
printf '  Image tag: %s\n' "$AZ_IMAGE_TAG"
printf '  SPA + SOAP API: https://%s\n' "$FQDN"
printf '  WSDL: https://%s/CustomerService.svc?wsdl\n' "$FQDN"

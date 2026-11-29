set -euo pipefail

validate() {
    local env="${1:-}"
    case "$env" in
        test|prod)
            return 0
            ;;
        *)
            echo "Usage: deploy-secrets test|prod" >&2
            return 1
            ;;
    esac
}

env="${1:-}"
validate "$env" || exit 1

ns="$env-cases"
scriptdir=$(dirname -- "${BASH_SOURCE[0]}")
secdir="$scriptdir/../.secrets/$ns"

echo $scriptdir
echo $secdir

kapply() {
    "$@" --dry-run=client -o yaml | kubectl apply -f -
}

kapply kubectl create namespace $ns

kapply kubectl create secret generic keycloak-secrets \
    -n $ns \
    --from-env-file="$secdir/keycloak-secrets.env"

kapply kubectl create secret generic keycloak-files \
    -n $ns \
    --from-file=keycloak.keytab="$secdir/keycloak.keytab" \
    --from-file=Contoso-Lab-Root-CA.crt="$secdir/Contoso-Lab-Root-CA.crt"

kapply kubectl create secret tls wildcard-tls \
    -n $ns \
    --cert="$secdir/wildcard.crt" \
    --key="$secdir/wildcard.key"

kapply kubectl create secret generic postgres-secrets \
    -n $ns \
    --from-env-file="$secdir/postgres-secrets.env" 

kapply kubectl create secret generic apiservice-secrets \
    -n $ns \
    --from-env-file="$secdir/apiservice-secrets.env" 

kubectl apply -k $scriptdir/overlays/$env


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

kapply() {
    "$@" --dry-run=client -o yaml | kubectl apply -f -
}

env="${1:-}"
validate "$env" || exit 1

ns="$env-cases"
scriptdir=$(dirname -- "${BASH_SOURCE[0]}")
secdir="$scriptdir/../.secrets/$ns"

set -a
source "${secdir}/.env"
set +a

helm upgrade --install "$ns" "$scriptdir" -n "$ns" \
 -f "${scriptdir}/values.${env}.yaml" \
 --create-namespace \
 --set-string "POSTGRES_PASSWORD=${POSTGRES_PASSWORD}" \
 --set-string "ConnectionStrings.casesdb=${CASES_CONNECTION_STRING}" \
 --set-string "keycloak.adminUsername=${admin_username}" \
 --set-string "keycloak.adminPassword=${admin_password}" \
 --set-file "keycloak.keytab=${secdir}/keycloak.keytab" \
 --set-file "tls.crt=${secdir}/wildcard.crt" \
 --set-file "tls.key=${secdir}/wildcard.key" 

kubectl create secret generic keycloak-secrets \
    -n cases \
    --from-literal=admin-username=admin \
    --from-literal=admin-password=admin \
    --from-file=keycloak.keytab=./keycloak.data/keycloak.keytab \
    --from-file=Contoso-Lab-Root-CA.crt=./keycloak.data/Contoso-Lab-Root-CA.crt \
    --dry-run=client \
    -o yaml
kubectl create secret tls keycloak-tls \
    -n cases \
    --cert=keycloak.data/tls.crt \
    --key=keycloak.data/tls.key \
    --dry-run=client \
    -o yaml
# Kustomize deployment

Set these values in `~/.secrets/.env`:

```dotenv
POSTGRES_PASSWORD=
KEYCLOAK_ADMIN_USERNAME=
KEYCLOAK_ADMIN_PASSWORD=
DEMO_USER_PASSWORD=
```

Place `keycloak.keytab`, `Contoso-Lab-Root-CA.crt`, `tls.crt`, and `tls.key`
in the same secrets directory. The directory can be overridden with
`SECRETS_DIR`.

Deploy the base, test, or production configuration with:

```sh
bash kustomize2/deploy.sh base
bash kustomize2/deploy.sh test
bash kustomize2/deploy.sh prod
```

The script creates or updates the Kubernetes Secrets before applying the
selected Kustomize configuration. The `.secrets/` directory is ignored by Git.

# OpenShift observability

The stack uses OpenShift User Workload Monitoring, OpenShift Logging with Loki,
SeaweedFS as single-node S3-compatible storage, TempoMonolithic, an OpenTelemetry
Collector, and Grafana. It is a lab setup, not highly available.

Grafana disables automatic updates of preinstalled plugins. Its bundled
datasource plugins are on a read-only image filesystem, and a failed automatic
update can leave a plugin unloaded and its datasource unavailable.

## Install

1. Apply `operators.yaml` with cluster-admin, then wait for the operator CSVs to
   reach `Succeeded`.
2. Create S3 credentials outside Git. Use a unique random secret; the access key
   below is an identifier, not a password:

   ```bash
   S3_SECRET="$(openssl rand -hex 32)"
   S3_CONFIG="{\"identities\":[{\"name\":\"cases-observability\",\"credentials\":[{\"accessKey\":\"cases-observability\",\"secretKey\":\"$S3_SECRET\"}],\"actions\":[\"Admin\",\"Read\",\"Write\",\"List\"]}]}"
   oc create secret generic seaweedfs-s3 -n observability \
     --from-literal=s3.json="$S3_CONFIG" \
     --dry-run=client -o yaml | oc apply -f -
   oc create secret generic loki-s3 -n openshift-logging \
     --from-literal=access_key_id=cases-observability \
     --from-literal=access_key_secret="$S3_SECRET" \
     --from-literal=bucketnames=loki-data \
     --from-literal=endpoint=http://seaweedfs.observability.svc.cluster.local:8333 \
     --from-literal=region=us-east-1 \
     --from-literal=s3ForcePathStyle=true \
     --dry-run=client -o yaml | oc apply -f -
   unset S3_SECRET S3_CONFIG
   ```

3. Apply `seaweedfs.yaml`; wait for its pod to become ready and create the
   `loki-data` and `tempo-data` buckets.
4. Create the Tempo S3 secret from the same credentials used by Loki, changing
   the bucket to `tempo-data`:

   ```bash
   oc get secret loki-s3 -n openshift-logging -o json |
     jq --arg bucket "$(printf tempo-data | base64 -w0)" \
       '{apiVersion:"v1",kind:"Secret",metadata:{name:"tempo-s3",namespace:"observability"},type:"Opaque",data:{endpoint:.data.endpoint,bucket:$bucket,access_key_id:.data.access_key_id,access_key_secret:.data.access_key_secret}}' |
     oc apply -f -
   ```
5. Before applying `grafana.yaml`, create an OpenShift OAuth client and store
   its secret in the `observability` namespace. The synced OpenShift groups
   `devops` and `developers` receive the Grafana Editor role; `helpdesk`
   receives Viewer. Users outside these groups cannot sign in. The OpenShift
   user API does not provide an email address, so Grafana uses the OpenShift
   username for its required email field.

   ```bash
   GRAFANA_HOST="cases-observability-route-observability.$(oc get ingress.config/cluster -o jsonpath='{.spec.domain}')"
   GRAFANA_OAUTH_SECRET="$(openssl rand -hex 32)"
   oc apply -f - <<EOF
   apiVersion: oauth.openshift.io/v1
   kind: OAuthClient
   metadata:
     name: grafana
   secret: ${GRAFANA_OAUTH_SECRET}
   grantMethod: auto
   redirectURIs:
     - https://${GRAFANA_HOST}/login/generic_oauth
   EOF
   oc apply -f - <<EOF
   apiVersion: v1
   kind: Secret
   metadata:
     name: grafana-oauth
     namespace: observability
   type: Opaque
   stringData:
     client-secret: ${GRAFANA_OAUTH_SECRET}
   EOF
   unset GRAFANA_HOST GRAFANA_OAUTH_SECRET
   ```

   Apply `logging.yaml`, `tracing.yaml`, and `grafana.yaml`. Create a
   short-lived Prometheus reader token for Grafana:

   ```bash
   oc create token grafana -n observability --duration=720h |
     sed 's/^/Bearer /' |
     oc create secret generic prometheus-token -n observability \
       --from-file=token=/dev/stdin --dry-run=client -o yaml |
     oc apply -f -
   ```

   Refresh this token before it expires. The `grafana` service account has
   read-only access to user-workload metrics, application logs, and traces.
   The `Cases API` dashboard is set to `suspend: true` so the Grafana Operator
   does not overwrite dashboard edits made in the UI. On a fresh installation,
   after applying `grafana.yaml` and before enabling Argo CD, temporarily
   resume its initial import and suspend it again:

   ```bash
   oc patch grafanadashboard cases-api -n observability --type=merge \
     -p '{"spec":{"suspend":false}}'
   oc wait --for=condition=DashboardSynchronized=True \
     grafanadashboard/cases-api -n observability --timeout=5m
   oc patch grafanadashboard cases-api -n observability --type=merge \
     -p '{"spec":{"suspend":true}}'
   ```

6. After merging the manifests, apply `argo/observability-app.yaml` once to let
   Argo CD manage the stack.

The ClusterLogForwarder forwards application logs from all user namespaces
(not infrastructure or audit logs); Loki retention is seven days. The
OpenTelemetry Collector sends traces to Tempo. The app disables OTLP
logs/metrics because logs use stdout and metrics are scraped from `/metrics`.
Roll out the `app/` chart to enable OTLP tracing in the API and frontend.

Grafana has Prometheus, Tempo, and Loki datasources. Get the Grafana and
Jaeger routes with:

```bash
oc get route cases-observability-route tempo-cases-traces-jaegerui -n observability
```

Grafana login is `admin`; retrieve its generated password locally with:

```bash
oc get secret cases-observability-admin-credentials -n observability \
  -o jsonpath='{.data.GF_SECURITY_ADMIN_PASSWORD}' | base64 -d
```

# 1. Stawianie klastra Single Node Openshift

## 1.1 Pobieranie oprogramowania

1. logujemy się na konsole `https://console.redhat.com/openshift/overview`
2. `create cluster`
3. domena AD `contoso.lab` więc **base domain** dla openshift musi być inne - `ocp.contoso.lab`
4. **Number of control plane nodes** ustawiamy na 1 (SNO)
5. **Host Discovery** podaje klucz publiczny ssh i pobieram obraz ISO
6. utworzyć VM i przydzielić już docelowe zasoby (32gb ram, )

# 2. Wstępna konfiguracja
## 2.1 Włączenie Developer Console
oc patch console.operator.openshift.io/cluster --type='merge' -p '{"spec":{"customization":{"perspectives":[{"id":"dev","visibility":{"state":"Enabled"}}]}}}'

# 2. Instalowanie operatorów
`Core platform > Ecosystem > Software Catalog > Red Hat OpenShift GitOps`

# 3. Kyecloak
1. stawiamy cert-manager
2. dodajemy wirtualny dysk do klastra
3. instalujemy operator LMV Storage
4. stawiamy operator postresql

```yml
apiVersion: lvm.topolvm.io/v1alpha1
kind: LVMCluster
metadata:
  namespace: openshift-lvm-storage
  name: test-lvmcluster
spec:
  storage:
    deviceClasses:
      - name: vg1
        fstype: xfs
        deviceSelector:
          paths:
            - /dev/vdb
        storageClassOptions:
          reclaimPolicy: Delete
          volumeBindingMode: WaitForFirstConsumer
        thinPoolConfig:
          chunkSizeCalculationPolicy: Static
          metadataSizeCalculationPolicy: Host
          name: thin-pool-1
          overprovisionRatio: 10
          sizePercent: 90
```

```yml
kind: Cluster
apiVersion: postgresql.cnpg.io/v1
metadata:
  name: pg-keycloak
  namespace: platform-auth
spec:
  instances: 1
  logLevel: info
  primaryUpdateStrategy: unsupervised
  storage:
    storageClass: lvms-vg1
    size: 1Gi
  walStorage:
    storageClass: lvms-vg1
    size: 1Gi
```

```bash
genpass() {
  local len="${1:-32}"
  LC_ALL=C tr -dc 'A-Za-z0-9!@#%^&*_+-=' < /dev/urandom | head -c "$len";
}

oc create secret generic keycloak-db \
  -n platform-auth \
  --from-literal=username='keycloak' \
  --from-literal=password="$(genpass)"
```

```yml
apiVersion: postgresql.cnpg.io/v1
kind: DatabaseRole
metadata:
  namespace: platform-auth
  name: keycloak
spec:
  login: true
  databaseRoleReclaimPolicy: retain
  passwordSecret:
    name: keycloak-db
  name: keycloak
  clientCertificate:
    enabled: true
  cluster:
    name: pg-keycloak
  inherit: true
  connectionLimit: -1
  ensure: present
status:
  applied: false
```

```yml
kind: Database
apiVersion: postgresql.cnpg.io/v1
metadata:
  name: keycloak
  namespace: platform-auth
spec:
  cluster:
    name: pg-keycloak
  name: keycloak
  owner: keycloak
status:
  applied: false
```

`platform-auth`

przetestowanie
```bash
oc get secret pg-prod-app -n prod-data -o jsonpath='{.data.username}{"\n"}{.data.password}{"\n"}' | while read line; do echo "$line" | base64 -d; echo ""; done
oc port-forward svc/pg-prod-rw 15432:5432 -n prod-data
# test connection przechodzi ale zrywa połączenie
```

```yml
apiVersion: k8s.keycloak.org/v2beta1
kind: Keycloak
metadata:
  name: keycloak
  namespace: platform-auth
  labels:
    app: sso
spec:
  instances: 1
  hostname:
    hostname: keycloak.contoso.lab
  http:
    tlsSecret: keycloak-tls-secret
  ingress:
    enabled: true
    tlsSecret: keycloak-tls-secret
  proxy:
    headers: xforwarded
  db:
    vendor: postgres
    host: pg-keycloak-rw
    database: keycloak
    usernameSecret:
      name: keycloak-db
      key: username
    passwordSecret:
      name: keycloak-db
      key: password
```

```bash
oc patch dns.operator/default --type=merge -p '
{
  "spec": {
    "servers": [
      {
        "name": "contoso-lab-dns",
        "zones": ["contoso.lab"],
        "forwardPlugin": {
          "upstreams": ["192.168.123.200"]
        }
      }
    ]
  }
}'
```

## Słowa kluczowe
- StorageClass sc
- Persistent Volume pv
- Persistent Volume Claims pvc
- Provisioner
- CSI Container Storage Interface
- lvmcluster
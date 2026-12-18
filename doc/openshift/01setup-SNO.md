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

ustaw storage class jako domyślny
```bash
oc annotate storageclass lvms-vg1 storageclass.kubernetes.io/is-default-class="true" --overwrite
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
          "upstreams": ["192.168.122.200"]
        }
      }
    ]
  }
}'
```

na DC:
```bash
Add-DnsServerResourceRecordA -ZoneName "contoso.lab" -Name "api.sno.ocp" -IPv4Address "192.168.122.123"
Add-DnsServerResourceRecordA -ZoneName "contoso.lab" -Name "api-int.sno.ocp" -IPv4Address "192.168.122.123"
Add-DnsServerResourceRecordA -ZoneName "contoso.lab" -Name "*.apps.sno.ocp" -IPv4Address "192.168.122.123"
```

dodajemy cert DC
```bash
oc patch keycloak keycloak -n platform-auth --type=merge -p '{
  "spec": {
    "truststores": {
      "contoso-dc": {
        "configMap": {
          "name": "contoso-dc-ca"
        }
      }
    }
  }
}'
```

### DNS
**linux** **systemd-resolved**
pliki konfiguracyjne `/etc/systemd/resolved.conf.d`
```ini
[Resolve]
DNS=192.168.122.200
Domains=~contoso.lab
```
następenie `systemctl reload systemd-resolved`

## Słowa kluczowe
- StorageClass sc
- Persistent Volume pv
- Persistent Volume Claims pvc
- Provisioner
- CSI Container Storage Interface
- lvmcluster

# 4. LDAP
tworzymy konto serwisowe na potrzeby LDAP svc-ocp-ldap

- url `ldaps://dc01.contoso.lab:636/OU=IT,DC=contoso,DC=lab?sAMAccountName?sub?(&(objectClass=user)(objectCategory=person))`
- bind dn `svc-ocp-ldap`
- bind password hasło usera
- ID dn
- Preferred username sAMAccountName
- name displayName
- email pusto

ustawiamy aby windows server korzystał z tego samego NTP co OpenShift (tempus2.gum.gov.pl)
```bash
w32tm /config /manualpeerlist:"tempus2.gum.gov.pl,0x8" /syncfromflags:manual /reliable:yes /update
Restart-Service w32time
w32tm /resync
w32tm /query /status
```

cert na potrzeby ldaps
```bash
$DnsNames = @("dc01.contoso.lab", "dc01")
$path = "$([Environment]::GetFolderPath('Desktop'))\dc01-ldaps-public.pam"
$Cert = New-SelfSignedCertificate `
    -DnsName $DnsNames `
    -CertStoreLocation "Cert:\LocalMachine\My" `
    -KeyAlgorithm RSA `
    -KeyLength 2048 `
    -HashAlgorithm SHA256 `
    -KeyUsage DigitalSignature, KeyEncipherment `
    -TextExtension @("2.5.29.37={text}1.3.6.1.5.5.7.3.1") `
    -NotAfter (Get-Date).AddYears(5)
Export-Certificate -Cert $Cert -FilePath $path -Type CERT
Import-Certificate -FilePath $path -CertStoreLocation "Cert:\LocalMachine\Root" | Out-Null
certutil -encode -f $path $path | Out-Null
```

konfiguracja ldap-sync

```bash
cat <<'EOF' > clusterrole-ldap-group-syncer.yaml
apiVersion: rbac.authorization.k8s.io/v1
kind: ClusterRole
metadata:
  name: ldap-group-syncer
rules:
- apiGroups:
  - user.openshift.io
  resources:
  - groups
  verbs:
  - get
  - list
  - create
  - update
  - patch
  - delete
EOF
cat <<'EOF' > ldap-sync.yaml
kind: LDAPSyncConfig
apiVersion: v1
url: ldaps://dc01.contoso.lab:636
insecure: false
ca: /etc/ldap/ca/ca.crt
bindDN: CN=svc-ocp-ldap,CN=Users,DC=contoso,DC=lab
bindPassword:
  file: /etc/ldap/secret/bindPassword
augmentedActiveDirectory:
  groupsQuery:
    baseDN: "OU=IT,DC=contoso,DC=lab"
    scope: sub
    derefAliases: never
    filter: (objectClass=group)
  groupUIDAttribute: dn
  groupNameAttributes: [ cn ]
  usersQuery:
    baseDN: "DC=contoso,DC=lab"
    scope: sub
    derefAliases: never
    filter: (&(objectClass=user)(objectCategory=person))
  userNameAttributes: [ sAMAccountName ]
  groupMembershipAttributes: [ memberOf ]
EOF
cat <<'EOF' > whitelist.txt
CN=helpdesk,OU=IT,DC=contoso,DC=lab
CN=devops,OU=IT,DC=contoso,DC=lab
CN=developers,OU=IT,DC=contoso,DC=lab
EOF
oc create configmap ldap-sync-config \
  --from-file=whitelist.txt=./whitelist.txt \
  --from-file=ldap-sync.yaml=./ldap-sync.yaml \
  -n openshift-config
oc create serviceaccount ldap-sync-sa -n openshift-config
oc apply -f clusterrole-ldap-group-syncer.yaml
oc adm policy add-cluster-role-to-user ldap-group-syncer -z ldap-sync-sa -n openshift-config
```

```yaml
apiVersion: batch/v1
kind: CronJob
metadata:
  name: ad-groups-sync
  namespace: openshift-config
spec:
  schedule: "*/15 * * * *"
  concurrencyPolicy: Forbid
  jobTemplate:
    spec:
      template:
        spec:
          serviceAccountName: ldap-sync-sa
          restartPolicy: OnFailure
          containers:
          - name: oc-sync
            image: registry.redhat.io/openshift4/ose-cli:latest
            command:
            - /bin/bash
            - -c
            - |
              set -euo pipefail
              oc adm groups sync \
                --sync-config=/etc/ldap/sync/ldap-sync.yaml \
                --whitelist=/etc/ldap/sync/whitelist.txt \
                --confirm
            volumeMounts:
            - name: ca-cert
              mountPath: /etc/ldap/ca
              readOnly: true
            - name: bind-secret
              mountPath: /etc/ldap/secret
              readOnly: true
            - name: sync-config
              mountPath: /etc/ldap/sync
              readOnly: true
          volumes:
          - name: ca-cert
            configMap:
              name: ldap-ca-6jl94
              items:
              - key: ca.crt
                path: ca.crt
          - name: bind-secret
            secret:
              secretName: ldap-bind-password-bh878
              items:
              - key: bindPassword
                path: bindPassword
          - name: sync-config
            configMap:
              name: ldap-sync-config
```

zamiast jawnego wskazywania grup, można pomyśleć nad:
> Jeśli jednak nie chcesz utrzymywać listy nazw konkretnych grup, masz dwa kompromisowe wyjścia:
> Szeroki groupsQuery.baseDN bez --whitelist: ustawiasz groupsQuery.baseDN na osobne OU w AD przeznaczone wyłącznie na grupy OpenShifta (np. OU=OpenShift-Groups,DC=contoso,DC=lab) i nie podajesz --whitelist. Wtedy każda nowa grupa wrzucona do tego OU w AD pojawi się w OpenShift automatycznie bez edytowania plików.
> Filtr LDAP w groupsQuery.filter: zamiast listy konkretnych DN w whitelist.txt możesz zawęzić filter np. do konwencji nazewniczej w AD, np. (&(objectClass=group)(cn=ocp-*)) — wtedy zaciągną się wszystkie grupy zaczynające się od ocp-.

potrzebna jest polityka z namespace openshift-config

```yaml
apiVersion: networking.k8s.io/v1
kind: NetworkPolicy
metadata:
  name: allow-ad-groups-sync-egress
  namespace: openshift-config
spec:
  podSelector: {}
  policyTypes:
    - Egress
  egress:
    # DNS do usługi klastra (172.30.0.10) oraz podów CoreDNS
    - to:
        - ipBlock:
            cidr: 172.30.0.10/32
        - namespaceSelector:
            matchLabels:
              kubernetes.io/metadata.name: openshift-dns
      ports:
        - protocol: UDP
          port: 53
        - protocol: TCP
          port: 53
        - protocol: UDP
          port: 5353
        - protocol: TCP
          port: 5353
    # LDAPS do kontrolera domeny AD
    - to:
        - ipBlock:
            cidr: 192.168.122.200/32
      ports:
        - protocol: TCP
          port: 636
    # Dostęp do API OpenShifta (np. gdy oc adm groups sync zapisuje grupy)
    - to:
        - ipBlock:
            cidr: 172.30.0.1/32
        - ipBlock:
            cidr: 192.168.122.123/32
      ports:
        - protocol: TCP
          port: 6443
```

```bash
oc adm policy add-cluster-role-to-group cluster-admin devops
oc adm policy remove-cluster-role-from-group self-provisioner system:authenticated system:authenticated:oauth
cat <<'EOF' | oc apply -f -
apiVersion: rbac.authorization.k8s.io/v1
kind: ClusterRoleBinding
metadata:
  name: self-provisioners
  annotations:
    rbac.authorization.kubernetes.io/autoupdate: "false"
roleRef:
  apiGroup: rbac.authorization.k8s.io
  kind: ClusterRole
  name: self-provisioner
subjects: []
EOF 
```

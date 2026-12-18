```bash
# ---
# wyłączamy tls w argo
k -n argocd patch cm argocd-cm --type merge -p '{"data":{"server.insecure":"true"}}'
k -n argocd patch deploy argocd-server --type='json' -p='[{"op":"add","path":"/spec/template/spec/containers/0/args/-","value":"--insecure"}]'
# restart
k -n argocd rollout restart deployment argocd-server
k get pods -n argocd

# ---
# dodajemy ingres z tls
k -n argocd create secret tls contoso-wildcard-tls --cert=../wildcard.crt --key=../wildcard.key
k apply -f ingress.yaml

# ---
# login admin, hasło z secret
k -n argocd get secret argocd-initial-admin-secret -o jsonpath="{.data.password}" | base64 -d; echo
```
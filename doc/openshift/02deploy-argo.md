`oc apply -f argo/cases-app.yaml`

trzeba pamiętać o label bo inaczej argocd nie ma uprawnien do tworzenia zasobów na tym namespace
operator widzi label i nadaje odpowiedni role binding
`oc label namespace cases argocd.argoproj.io/managed-by=openshift-gitops`
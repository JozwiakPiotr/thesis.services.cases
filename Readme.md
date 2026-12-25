# TODO
- [x] cert-manager
  - [x] utwórzyć Root CA
  - [x] utwórzyć wildcard TLS dla keycloak
- [x] LDAP openshift
  - [x] dodać użytkowników deweloper, admin, helpdesk, negocjator, manadżer
  - [x] synchronizacja
  - [x] sprawdzić czy pracownik poza IT nie może się zalogować
- [x] utworzyć realm
- [x] zintegrować keycloak 
  - [x] analiza błędu jwt (naprawiło się samo?)
  - [x] dodać keytab
  - [x] keycloak musi zaufać certowi od DC
  - [x] GPO rozsyłanie certa KC
  - [x] skoigurowanie DNS
  - [x] dodanie GPO SPNEGO 
- [x] wdrożenie aplikacji
  - [x] konfiguracja secretów connection string do bazy
  - [x] utworzenie bazy danych i użytkowników
  - [x] dodanie route/ingress
- [ ] dodanie CI/CD
  - [ ] testy, wypychanie obrazu
  - [ ] kiedy argo robi sync, tagi itp
- [ ] przeczytać dokumentacje keycloak, operator i keytab (kerberos)

# NICE TO HAVE
- adcs-issuer
  - offline Root CA
  - AD CS

# Openshift

**dashboard** `https://console-openshift-console.apps.sno.ocp.contoso.lab`

**oc** 

# OIDC
- [ ] https://kubernetes.io/docs/tasks/administer-cluster/dns-custom-nameservers/
- [ ] https://learn.microsoft.com/en-us/aspnet/core/security/authentication/configure-oidc-web-authentication?view=aspnetcore-10.0

# certy AD CS

- [x] https://damianvandermerwe.com/blog/keycloak-kerberos-sso-active-directory
- [ ] https://learn.microsoft.com/en-us/windows-server/security/kerberos/kerberos-authentication-overview
- [ ] https://learn.microsoft.com/en-us/windows/win32/ad/service-principal-names
- [ ] https://learn.microsoft.com/en-us/troubleshoot/windows-server/windows-security/kerberos-authentication-troubleshooting-guidance
- [ ] RFC 4120
- [ ] Microsoft MS-KILE (Kerberos Protocol Extensions)
- [ ] Red Hat Enterprise Linux – Windows Integration Guide (integracja linux - AD)
- [ ] Oficjalna dokumentacja MIT Kerberos (MIT Kerberos Documentation)
- [ ] man krb5.conf
- [ ] man sssd-ad
- [ ] man net
- [ ] kinit
- [ ] klist
- [ ] ktutil
- [ ] RFC 4178 – The Simple and Protected Generic Security Service Application Program Interface (GSS-API) Negotiation Mechanism
- [ ] RFC 4559 – SPNEGO-based Kerberos and NTLM HTTP Authentication in Microsoft Windows

Wygenerować self signed, dodać GPO, eksportować do kubernetes

- [ ] https://www.qcecuring.com/blog/ad-cs-complete-architecture-guide
- [ ] https://dinika-15.medium.com/installing-active-directory-certificate-services-ad-cs-4db7d0950289
- [ ] https://learn.microsoft.com/en-us/windows-server/identity/ad-cs/active-directory-certificate-services-overview
- [ ] https://learn.microsoft.com/en-us/windows-server/identity/ad-cs/ml-dsa-overview
- [ ] https://learn.microsoft.com/en-us/windows-server/identity/ad-cs/certification-authority-role
- [ ] https://learn.microsoft.com/en-us/windows-server/identity/ad-cs/certificate-authority-web-enrollment
- [ ] https://learn.microsoft.com/en-us/windows-server/identity/ad-cs/certificate-enrollment-web-service
- [ ] https://learn.microsoft.com/en-us/windows-server/identity/ad-cs/certificate-enrollment-policy-web-service-overview
- [ ] https://learn.microsoft.com/en-us/windows-server/identity/ad-cs/network-device-enrollment-service-overview
- [ ] https://learn.microsoft.com/en-us/windows-server/identity/ad-cs/use-policy-module-with-network-device-enrollment-service
- [ ] https://learn.microsoft.com/en-us/windows-server/identity/ad-cs/certificate-trust
- [ ] https://learn.microsoft.com/en-us/windows-server/identity/ad-cs/certificate-template-concepts
- [ ] https://learn.microsoft.com/en-us/windows-server/identity/ad-cs/pki-design-considerations
- [ ] https://learn.microsoft.com/en-us/windows-server/identity/ad-cs/manage-certificate-templates
- [ ] https://learn.microsoft.com/en-us/windows-server/identity/ad-cs/request-renew-certificates-certificates-mmc
- [ ] https://learn.microsoft.com/en-us/windows-server/identity/ad-cs/review-dispose-pending-certificate-requests
- [ ] https://learn.microsoft.com/en-us/windows-server/identity/ad-cs/configure-key-archival-recover-private-keys
- [ ] https://learn.microsoft.com/en-us/windows-server/identity/ad-cs/distribute-certificates-group-policy
- [ ] https://learn.microsoft.com/en-us/windows-server/identity/ad-cs/export-certificate-private-key
- [ ] https://learn.microsoft.com/en-us/windows-server/identity/ad-cs/inspect-certificates-manage-certificate-stores
- [ ] https://learn.microsoft.com/en-us/windows-server/identity/ad-cs/configure-trusted-roots-disallowed-certificates
- [ ] https://learn.microsoft.com/en-us/windows-server/identity/ad-cs/disable-weak-cryptographic-algorithms?
- [ ] https://learn.microsoft.com/en-us/windows-server/identity/ad-cs/configure-certificate-enrollment-web-servicetabs=certutil
- [ ] https://learn.microsoft.com/en-us/windows-server/identity/ad-cs/configure-certificate-enrollment-policy-web-service
- [ ] https://learn.microsoft.com/en-us/windows-server/identity/ad-cs/certificate-enrollment-certificate-key-based-renewal
- [ ] https://learn.microsoft.com/en-us/windows-server/identity/ad-cs/request-certificate-windows-server
- [ ] https://learn.microsoft.com/en-us/windows-server/identity/ad-cs/retrieve-base-and-delta-crl
- [ ] https://learn.microsoft.com/en-us/windows-server/identity/ad-cs/submit-pkcs-certificate-request
- [ ] https://learn.microsoft.com/pl-pl/shows/introtoad/03

# Projektowanie
- [ ] https://chrlschn.dev/blog/2024/01/a-practical-guide-to-modular-monoliths/
- [ ] https://github.com/CharlieDigital/dn8-modular-monolith
- [ ] https://www.jimmybogard.com/vertical-slice-architecture/
- [ ] https://www.kamilgrzybek.com/blog/posts/feature-folders
- [x] https://www.architecture-weekly.com/p/my-thoughts-on-vertical-slices-cqrs
- [ ] https://www.youtube.com/watch?v=oAoaMlS1PWo
- [ ] https://www.youtube.com/watch?v=iY7LO289qnQ

# AI
## do przeczytania
- [ ] https://developers.openai.com/api/docs/guides/prompt-engineering?- [ ] api-mode=responses
- [ ] https://developers.openai.com/cookbook
- [ ] https://github.com/anthropics/prompt-eng-interactive-tutorial
- [ ] https://cloud.google.com/discover/what-is-prompt-engineering
- [ ] https://ai.google.dev/gemini-api/docs/prompting-strategies
- [ ] https://learnprompting.org/
- [ ] https://www.promptingguide.ai/
- [ ] https://langfuse.com/guides/cookbook

## narzędzia
https://platform.openai.com/tokenizer

# Trello
https://trello.com/b/aZhT702Y/debt-collection
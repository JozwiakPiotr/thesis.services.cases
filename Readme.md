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
- [x] dodanie CI/CD
  - [x] workflow GitHub Actions: testy, walidacja chartu, build i publikacja obu obrazów do GHCR
  - [x] jeden PR aktualizujący tagi `apiservice` i `debtorapp`
  - [x] konfiguracja sekretu, ochrony `master` i dostępu klastra do obrazu
- [ ] payments
  - [x] ręczne dodawanie wpłat (w szczegółach sprawy; jawny podział na kapitał, odsetki i koszty)
  - [ ] cykliczne naliczanie odsetek według rocznej stopy od pozostałego kapitału
- [x] rozpoczęcie obsługi sprawy
- [x] wyświetlanie szczegółów sprawy
  - kwota ile, spłacono, zostało do zapłaty
  - odsetki ile, spłacono, zostało do zapłaty
  - razem do zapłaty zostało
- [x] import spraw przez excel
- [ ] import wpłat przez excel
- [x] wyszukiwanie spraw
  - filtry: przypisane do mnie (negocjator), identyfikator, aktywna
  - widok: `/` (filtry nad listą spraw)
- [x] dodawanie spraw do wydzwonienia
  - nie dzwonimy na sprawy gdzie była deklaracja spłaty i nie została złamana
- [x] automatyczne zamykanie sprawy
  - gdy pozostały kapitał i odsetki wynoszą zero (koszty dodatkowe nie blokują zamknięcia)
  - albo po 30 dniach od rozpoczęcia obsługi sprawy
- [ ] emulator dialera
  - status agenta (gotowy do rozmowy/niedostępny)
  - podczas rozmowy widzimy szczegóły sprawy dla której dzwonimy
  - pod koniec rozmowy można wyklikać czy ktoś złożył deklaracje spłaty
  - można dodać notatkę
- [ ] raporty skuteczności ściągania długów
  - może je generować menadżer
  - menu raportów jest widoczne dla menadżera
- [ ] automatyczne generowanie faktury
  - po zamknięciu sprawy
  - przy pełnej spłacie podstawa prowizji to pełna kwota konta, w pozostałych przypadkach suma faktycznie zebranych wpłat
  - tymczasowa stawka prowizji wynosi 10%; można ją zmienić przez `Commission:RatePercent` (zmienna środowiskowa `Commission__RatePercent`, w Helm `commission.ratePercent`)
- [ ] lepsze UI
  - po lewej stronie menu (sprawy, raporty, dialer, importy itp)
  - potem sub-menu na górze
  - dodawanie sprawy przez przycisk dodaj sprawę i dopiero wtedy pojawia się formularz

## Import spraw z Excela

Menadżer może zaimportować sprawy na stronie `/cases/import` w aplikacji. Plik musi zawierać arkusz `Cases`; każdy niepusty wiersz od drugiego wiersza oznacza jedną sprawę. Nagłówki (wielkość liter nie ma znaczenia) muszą wystąpić dokładnie raz; kolejność kolumn może być dowolna:

| Nagłówek | Wymagany | Oczekiwana wartość |
| --- | --- | --- |
| `CreditorId` | tak | tekst będący identyfikatorem GUID wierzyciela |
| `DebtorName` | tak | imię i nazwisko / nazwa dłużnika, maks. 200 znaków |
| `TaxId` | tak | identyfikator podatkowy jako tekst (zachowuje zera wiodące), maks. 50 znaków |
| `ExternalReferenceNumber` | tak | zewnętrzny numer referencyjny, maks. 200 znaków |
| `DocumentNumber` | tak | numer dokumentu, maks. 200 znaków |
| `IssueDate` | tak | data Excela albo tekst `RRRR-MM-DD` |
| `DueDate` | tak | data Excela albo tekst `RRRR-MM-DD`, nie wcześniejsza niż `IssueDate` |
| `Country` | tak | dwuliterowy kod kraju, np. `PL` |
| `City` | tak | miasto, maks. 200 znaków |
| `PostalCode` | tak | kod pocztowy, maks. 30 znaków |
| `Street` | nie | ulica, maks. 200 znaków |
| `BuildingNumber` | tak | numer budynku, maks. 50 znaków |
| `ApartmentNumber` | nie | numer lokalu, maks. 50 znaków |

Przykładowy wiersz danych: `d867b81b-762c-4a59-9abd-90dcc404d11b | Ada Example | 0012345678 | EXT-001 | DOC-001 | 2026-01-02 | 2026-02-02 | PL | Warsaw | 00-001 | Main Street | 10 |` (kolumny w kolejności z tabeli; ostatnia wartość jest pusta). Wymagane wartości tekstowe należy wprowadzić jako tekst komórki, a nie formułę. Import przyjmuje pliki do 5 MiB i maksymalnie 500 wierszy spraw. Błędne wiersze są pokazane z numerem wiersza i opisem walidacji; poprawne wiersze są zapisane atomowo w jednej transakcji.

## Import wpłat z Excela

Manager może zaimportować wpłaty na stronie `/payments/import` albo przez endpoint `POST /api/payments/import` w Payments API. Plik `.xlsx` musi zawierać wyłącznie arkusz `Payments` z nagłówkami (każdy dokładnie raz; kolejność może być dowolna):

| Nagłówek | Wymagany | Oczekiwana wartość |
| --- | --- | --- |
| `CaseId` | tak | tekst będący identyfikatorem GUID sprawy z istniejącym kontem finansowym |
| `ExternalId` | tak | tekstowy identyfikator płatności, maks. 128 znaków |
| `PaymentDate` | tak | data Excela albo tekst ISO 8601 |
| `TotalAmount` | tak | dodatnia wartość liczbowa, maks. 2 miejsca dziesiętne |
| `PrincipalAllocation` | tak | nieujemna wartość liczbowa, maks. 2 miejsca dziesiętne |
| `InterestAllocation` | tak | nieujemna wartość liczbowa, maks. 2 miejsca dziesiętne |
| `AdditionalCostsAllocation` | tak | nieujemna wartość liczbowa, maks. 2 miejsca dziesiętne |

Przykładowy wiersz: `d867b81b-762c-4a59-9abd-90dcc404d11b | receipt-2026-001 | 2026-12-01 | 300.00 | 250.00 | 40.00 | 10.00`. Identyfikatory należy zapisać jako tekst, datę można podać jako komórkę daty Excela lub tekst ISO 8601, a kwoty jako wartości liczbowe. Alokacje muszą sumować się do kwoty całkowitej, nie przekraczać pozostałych sald konta, a data nie może być przyszła. Plik może mieć maksymalnie 5 MiB i 500 wierszy płatności.

Każdy wiersz jest rozliczany niezależnie i otrzymuje wynik `Imported`, `Duplicate` albo `Failed`; nieudane wiersze nie są raportowane jako zaimportowane. Idempotencja jest wymuszana dla pary konto + `ExternalId`, także przez unikalny indeks bazy danych. Ponowne przesłanie tego samego identyfikatora dla danego konta zwraca jawny wynik duplikatu, bez ponownego zwiększenia salda.

Po zamknięciu sprawy system zapisuje jedną fakturę prowizyjną na sprawę, z podstawą, stawką, kwotą i walutą. Pełna kwota konta obejmuje kapitał, naliczone odsetki i koszty dodatkowe; suma zebranych wpłat obejmuje faktycznie zaksięgowane alokacje na te trzy pozycje. Jeśli całe saldo konta zostało zebrane, podstawa obejmuje pełną kwotę konta; w przeciwnym razie jest sumą kwot faktycznie zaksięgowanych na koncie. Generowanie ponawia się przy kolejnych cyklach, gdy dane konta w Payments API są chwilowo niedostępne. Stawka `Commission:RatePercent` ma jawny, tymczasowy domyślny poziom 10% i można ją nadpisać konfiguracją aplikacji lub wartością Helm `commission.ratePercent`.

# NICE TO HAVE
- adcs-issuer
  - offline Root CA
  - AD CS

# Openshift

**dashboard** `https://console-openshift-console.apps.sno.ocp.contoso.lab`

**oc** 

## CI/CD

Workflow znajduje się w `.github/workflows/cicd.yml`. Pull request do `master` uruchamia testy .NET, walidację chartu Helm i kontrolny build wszystkich obrazów aplikacji. Po scaleniu zmian w `src/` workflow publikuje obrazy przez `docker compose build --push`, tagując je SHA commita, a następnie otwiera jeden PR aktualizujący tagi w `app/values.yaml`. Obrazy mają osobne repozytoria GHCR, ale tagi są aktualizowane razem. Po scaleniu PR-a Argo CD synchronizuje chart z gałęzi `master`. Ponieważ tagi wskazują SHA commita, Deploymenty mogą zostać zrestartowane po każdym takim wdrożeniu, nawet jeśli zawartość jednego obrazu się nie zmieniła. Pipeline nie łączy się bezpośrednio z klastrem.

Po skonfigurowaniu sekretu uruchom ręcznie workflow przez `workflow_dispatch` na `master`, aby opublikować pierwsze wersje obu obrazów. Później oba obrazy są publikowane po zmianach w kodzie lub konfiguracji budowania.

Budowanie i publikowanie korzysta z definicji `apiservice`, `debtorapp` i `paymentsapi` w `docker-compose.yml`. Workflow wskazuje te usługi jawnie, więc nie publikuje obrazów zależności `postgres` i `keycloak`.

Przed uruchomieniem workflow skonfiguruj:

1. Sekret repozytorium `CI_PR_TOKEN` jako fine-grained Personal Access Token ograniczony do tego repozytorium, z uprawnieniami `Contents: Read and write` oraz `Pull requests: Read and write`. Jest używany do utworzenia PR-u, którego zdarzenie uruchomi walidację chartu.
2. Reguły ochrony `master`: wymagaj PR-u i pozytywnego checka `validate`; zabroń bezpośredniego pushowania.
3. W Argo CD ustaw źródło chartu na ścieżkę `app` i gałąź `master`, z automatycznym sync.
4. Ustaw pakiety GHCR (`apiservice`, `debtorapp` i `paymentsapi`) jako publiczne, aby OpenShift mógł pobierać obrazy bez poświadczeń. Jeśli mają pozostać prywatne, skonfiguruj w namespace `imagePullSecret`.

Workflow buduje obrazy `CasesApp.ApiService`, `DebtorApp` i `PaymentsApp.ApiService`. Sekrety aplikacji, keytab i poświadczenia klastra nie powinny trafiać do Git ani do tego pipeline'u.

## Płatności lokalnie

Aby lokalnie uruchomić formularz wpłaty i salda w szczegółach sprawy, włącz opcjonalny profil `payments`:

```bash
docker compose --profile payments up --build
```

Wpłata wymaga roli managera oraz jawnego podziału kwoty na kapitał, odsetki i koszty. Payments API codziennie nalicza odsetki według rocznej stopy zapisanej na koncie, proporcjonalnie do pozostałego kapitału; naliczanie rozpoczyna się od daty przekazania sprawy. Chart tworzy bazę `payments` i rolę `paymentsapi` przez CloudNativePG, gdy `payments.enabled` jest włączone przez PR aktualizujący obrazy. Przed scaleniem takiego PR-a w namespace `cases` musi istnieć Secret `paymentsapi-db-credentials` typu `kubernetes.io/basic-auth`, zawierający `username`, `password` oraz klucz `PAYMENTS_CONNECTION_STRING`; secret jest używany przez Operatora i API, nie trafia do Git. Użyj connection stringa z hostem `pg-cases-rw`, bazą `payments` i użytkownikiem `paymentsapi`.

## Bezpieczeństwo kontenerów

Obrazy API i DebtorApp uruchamiają proces jako nie-root (`USER $APP_UID`). Deploymenty w Helmie dodatkowo wymagają niezerowego UID, wyłączają eskalację uprawnień, usuwają wszystkie capabilities i używają profilu seccomp `RuntimeDefault`. Nie ustawiają UID na sztywno, dzięki czemu OpenShift może przydzielić UID z zakresu projektu.

Wdrożenie zakłada użycie standardowego SCC `restricted`/`restricted-v2` w namespace. Nie należy przyznawać aplikacjom SCC `anyuid`. Po wdrożeniu można sprawdzić efektywnego użytkownika procesu poleceniem `oc exec deploy/apiservice -- id` oraz `oc exec deploy/debtorapp -- id`; UID nie powinien wynosić `0`.

## Monitoring

Na klastrze OpenShift włączono User Workload Monitoring przez `cluster-monitoring-config` (`enableUserWorkload: true`). Cases API i wdrożone Payments API udostępniają metryki OpenTelemetry/Prometheus pod `/metrics`; endpointy są dostępne przez wewnętrzne Service, bez publicznych Route. Chart Helm tworzy `ServiceMonitor` dla obu API, odpytujący je co 30 sekund.

Po wdrożeniu nowego obrazu API i synchronizacji chartu przez Argo CD sprawdź:

```bash
oc get pods -n openshift-user-workload-monitoring
oc get servicemonitor apiservice,paymentsapi -n cases
```

W konsoli OpenShift przejdź do **Observe → Metrics** i sprawdź `up{namespace="cases",service="apiservice"}` oraz (po wdrożeniu płatności) `up{namespace="cases",service="paymentsapi"}` — wartość `1` oznacza, że Prometheus zbiera metryki API.

## Przypisywanie negocjatorów

Cases API synchronizuje grupę `negotiators` z realm `cases` do lokalnej tabeli co 5 minut. Użytkowników identyfikuje niezmienny Keycloak user ID (`sub`), a odebranie członkostwa dezaktywuje lokalny rekord bez usuwania historii przypisań. Managerzy widzą wszystkie sprawy i mogą je przypisywać; negocjatorzy widzą tylko aktywne sprawy przypisane do ich `sub`. API wymaga claimu `groups` w tokenie użytkownika z wartościami grupy (`managers` i `negotiators`, także w formie ścieżki `/managers`).

Lista spraw obsługuje filtrowanie po identyfikatorze (bez uwzględniania wielkości liter), aktywnym statusie i przypisaniu do aktualnego użytkownika. Filtr przypisania korzysta wyłącznie z `sub` w uwierzytelnionym tokenie; negocjatorzy pozostają ograniczeni do własnych spraw niezależnie od parametrów żądania.

## Kolejka dialera

Negocjator może dodać przypisane aktywne sprawy do własnej kolejki na stronie `/dialer`, rozpocząć rozmowę bezpośrednio z kolejki albo usunąć sprawę z kolejki. Kolejka jest zapisywana w bazie i odświeżana wraz ze stanem dialera. Sprawa z oczekującą deklaracją spłaty nie pojawia się jako dostępna do wydzwonienia i API odrzuca próbę dodania jej do kolejki do czasu upłynięcia terminu deklaracji; po jego przekroczeniu sprawa może zostać wydzwoniona, a deklaracja zostaje oznaczona jako złamana przy rozpoczęciu rozmowy. Endpointy kolejki działają wyłącznie dla aktywnego negocjatora i jego przypisanych, aktywnych spraw.

## Rozpoczęcie obsługi sprawy

Manager może rozpocząć obsługę sprawy ze statusem `Draft` bezpośrednio z listy spraw w DebtorApp. Powoduje to przejście do statusu `Active`; przycisk nie jest pokazywany dla pozostałych statusów. Endpoint wymaga członkostwa w grupie `managers`, zwraca `204` po powodzeniu, `404` dla nieistniejącej sprawy i `409` gdy sprawa nie jest już w stanie `Draft`.

Chart tworzy `KeycloakOIDCClient/cases-api-admin` w namespace Operatora (domyślnie `platform-auth`). Keycloak musi mieć włączone `client-admin-api:v2`. Przed reconciliacją Operator wymaga w tym samym namespace Secret `keycloak-admin` z kluczami `client-id` i `client-secret`; klient OIDC o tym ID musi istnieć w realm `master` i mieć uprawnienia administracyjne potrzebne Operatorowi. Ten bootstrap wykonuje administrator Keycloak.

Sekret backendowego klienta `cases-api-admin` musi być dostępny pod tą samą nazwą i kluczem w namespace `cases` oraz namespace Keycloak. Sekret w namespace Keycloak musi mieć etykietę `operator.keycloak.org/kind: KeycloakOIDCClient`. Sekretów nie zapisuj w repozytorium ani w `values.yaml`.

Operatorowe pole `serviceAccountRoles` przyjmuje role realm lub role danego klienta, ale nie mapuje bezpośrednio ról innego klienta, np. `realm-management`. Dlatego w realm `cases` utwórz realm role composite `cases-api-negotiator-reader` i dodaj do niej role klienta `realm-management`: `query-groups`, `query-users` oraz `view-users`. Wartość `keycloak.adminClientServiceAccountRoles` wskazuje tę composite; klient backendu nie potrzebuje uprawnień do modyfikowania użytkowników.

Jeśli trzeba dokończyć bootstrap przez GUI: w realm `master` utwórz poufnego klienta OIDC o ID zgodnym z `client-id` w Secret `keycloak-admin`, włącz service accounts i ustaw jego sekret zgodny z `client-secret` w tym Secrecie. Nadaj temu service account uprawnienia wymagane przez zainstalowaną wersję Admin API do zarządzania klientami; nie dawaj globalnej roli `admin`, jeśli da się zastosować węższe uprawnienia. Następnie w realm `cases` utwórz wspomnianą composite i przypisz do niej trzy role `realm-management`; Operator przypisze ją service account `cases-api-admin`.

Klient Keycloak `debtorapp` musi mieć mapper członkostwa grup w access tokenie: `oidc-group-membership-mapper`, claim `groups`, `access.token.claim=true`, `full.path=false`. Bez tego API nie rozpozna grupy `managers` i ukryje formularz dodawania spraw oraz przypisania. Lokalny realm import konfiguruje ten mapper automatycznie; na istniejącym realmie OpenShift dodaj go do klienta `debtorapp` i zaloguj się ponownie, aby wydać token z claimem.

## Automatyczne zamykanie spraw

Cases API sprawdza sprawy cyklicznie (domyślnie co 5 minut). Aktywna sprawa zamyka się po 30 dniach od `ActivatedAt` niezależnie od dostępności Payments API. Wcześniejsze zamknięcie następuje, gdy pozostały kapitał **i** odsetki wynoszą zero; pozostałe koszty nie są warunkiem. Zapisane `ClosedAt` i `ClosureReason` wskazują czas i przyczynę (`ActivationPeriodElapsed` albo `PaidPrincipalAndInterest`). Błędy odczytu salda są logowane, a saldo jest ponawiane przy kolejnym przebiegu.

Chart tworzy klient OIDC `cases-api-auto-close` jako service account. Przed instalacją utwórz Secret `cases-api-auto-close-credentials` z kluczem `client-secret` i tą samą wartością w namespace `cases` oraz namespace Keycloak (`platform-auth` domyślnie); sekret w namespace Keycloak musi mieć etykietę `operator.keycloak.org/kind: KeycloakOIDCClient`. Nie umieszczaj sekretu w repozytorium ani `values.yaml`. Tożsamość jest ograniczona w Payments API do endpointu salda; tworzenie kont i zapisy wpłat wymagają grupy managerów. Payments API może pozostać niedostępne — reguła 30 dni działa niezależnie, a odczyty salda zostaną ponowione.

Wartości Helm wskazują `keycloak.adminApiBaseAddress` na Admin API dostępny z poda API, ustawiają realm, ID klienta i interwał synchronizacji. API montuje wyłącznie `ca.crt` z sekretu `debtorapp-tls` (wystawionego przez ten sam `platform-ca-issuer`) i używa go jako zaufanego CA dla połączeń HTTPS do Admin API. Walidacja nazwy hosta i łańcucha certyfikatu pozostaje włączona; nie zastępuj jej akceptowaniem dowolnych certyfikatów.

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
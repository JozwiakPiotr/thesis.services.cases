# Provisioning aplikacji na OpenShift przez Argo CD

> Ten dokument opisuje uzgodniony projekt provisioningowy. Nie oznacza, że opisane
> operatory, integracje ani zasoby są już wdrożone.

## Cel

Deweloper zgłasza aplikację jako deklaratywny request w Git. Po scaleniu Argo CD
provisionuje granicę aplikacji oraz wybrane usługi: bazę danych, wewnętrzny
endpoint i integrację Keycloak. Sekrety są przechowywane w HashiCorp Vault.

## Zakres MVP

- Implementacja zaczyna się jako prototyp w tym repozytorium. Docelowo requesty
  wszystkich aplikacji i wspólny katalog dozwolonych źródeł trafią do osobnego,
  centralnego repozytorium platform GitOps.
- Pierwszym i jedynym środowiskiem jest `dev` na obecnym klastrze SNO. `test` i
  `prod` wymagają późniejszej konfiguracji i odpowiednich klastrów.
- Request jest plikiem YAML, po jednym na aplikację. Zmiany wykonuje się przez
  aktualizację pliku; wycofanie aplikacji deklaruje się jawnie przez
  `lifecycle: retired`, a nie przez usunięcie pliku.
- Merge uruchamia provisioning. Każda osoba z prawem zapisu do repozytorium może
  samodzielnie scalić request — niezależna akceptacja nie jest bramką, również
  dla przyszłych środowisk. Uprawnienie do merge oznacza zaufanie do uruchomienia
  provisioningu.
- `appId` jest unikalny, zapisany małymi literami w formacie kebab-case. Nazwy
  namespace, hostów i ścieżek Vault generuje platforma na jego podstawie.
- Request wskazuje zaufane repozytorium workloadu z allowlisty, ścieżkę oraz
  przypięty tag lub commit. Nie przyjmuje dowolnych źródeł Git.

## Argo CD i izolacja

- Tworzony jest jeden Argo CD `AppProject` na aplikację.
- Każda aplikacja ma osobny OpenShift Project/namespace w każdym środowisku.
- `AppProject` ogranicza źródła Git, docelowe klastry i namespace'y do zakresu
  aplikacji. Workloady mogą tworzyć wyłącznie dozwolone zasoby namespaced.
- Aplikacje nie otrzymują uprawnień do zasobów cluster-scoped, takich jak CRD,
  ClusterRole, Namespace czy SCC.
- Argo CD ApplicationSet i deklaratywne zasoby Git są podstawowym mechanizmem
  reconciliacji. Nie powstaje własny portal ani provisioning API w MVP.

## Usługi

### PostgreSQL

- Platform team instaluje i utrzymuje operator oraz współdzieloną instancję
  PostgreSQL.
- Request zawiera opcję „potrzebuję bazy”. Provisioning tworzy osobną bazę
  i dedykowanego użytkownika dla każdej aplikacji i środowiska; credentials
  nie są współdzielone między środowiskami.
- Connection string i credentials są zapisywane w ścieżce Vault aplikacji
  i środowiska. Wartości sekretów nie trafiają do Git.
- Backupy mają retencję 7 dni.
- Rozmiary i limity baz wybierane z katalogu są poza MVP.

### HashiCorp Vault

- Vault jest źródłem prawdy dla sekretów aplikacji.
- Platform team zarządza External Secrets Operator (ESO). ESO używa Vault
  Kubernetes auth z polityką ograniczoną do ścieżki konkretnej aplikacji
  i środowiska.
- ESO synchronizuje do namespace tylko sekrety wymagane przez workload.
- Ścieżki Vault są generowane deterministycznie na podstawie `appId`
  i środowiska.

### Keycloak

- Platform team utrzymuje operator i współdzieloną instancję Keycloak.
- Używany jest współdzielony realm zarządzany przez platformę dla danego
  środowiska; provisioning nie tworzy osobnego Keycloak ani realmu dla każdej
  aplikacji.
- Request może deklarować wiele komponentów. Osobny client tworzony jest tylko
  dla potrzebnego komponentu i profilu; API audience deklaruje się oddzielnie.
- Profile MVP: web confidential, SPA z PKCE oraz service-to-service.
- Scopes, role i audience wybiera się z centralnej allowlisty. Request nie może
  samodzielnie dodawać nowych uprawnień.
- Jeśli zainstalowany operator nie udostępnia odpowiedniego CRD, provisioning
  może użyć wąskiego adaptera/job korzystającego z oficjalnego API. Sekrety
  clientów trafiają do Vault, nie do Git.

### Wewnętrzny endpoint

- Ekspozycja jest opcjonalna i realizowana przez HTTPS OpenShift Route.
- Host generuje platforma w zatwierdzonej wewnętrznej domenie; request nie
  przyjmuje dowolnego hosta.
- Dostęp ma być ograniczony do sieci firmowej, bez wystawiania do Internetu.
  Sama Route nie określa zasięgu sieciowego — wymagane są właściwe DNS,
  konfiguracja ingress/routera i łączność z sieci firmowej.

## Wycofanie aplikacji

Zmiana na `lifecycle: retired` wycofuje workload i Route oraz wyłącza dostęp
przez client Keycloak i użytkownika bazy danych. Sama baza i ścieżka Vault
pozostają do ręcznego sprzątnięcia:

- brak automatycznego kasowania bazy lub ścieżki Vault;
- brak automatycznego ticketu, terminu ani przypisanego właściciela sprzątnięcia;
- inventory/raport pozostawionych zasobów jest poza MVP.

Usunięcie pliku requestu nie jest obsługiwanym sposobem wycofania aplikacji.
Implementacja musi zapobiec przypadkowemu potraktowaniu takiego usunięcia jako
bezpiecznej operacji decommission.

## Poza MVP

- Uruchamianie workflow przez GitHub Actions `workflow_dispatch`.
- Katalog rozmiarów i limitów baz.
- Inventory/raport osieroconych zasobów.
- Konfiguracja środowisk `test` i `prod`.

## Warunki przed implementacją

Przed wyborem konkretnych manifestów i integracji trzeba sprawdzić w klastrze:

- zainstalowany operator PostgreSQL i wspierany sposób tworzenia baz
  oraz użytkowników;
- operator Keycloak i wspierany sposób zarządzania clientami;
- instalację i konfigurację ESO, Vault Kubernetes auth oraz polityki dostępu;
- wewnętrzną domenę, DNS, certyfikaty i adres ingress/routera dostępny z sieci
  firmowej.

Platform team odpowiada za instalację i utrzymanie operatorów oraz współdzielonych
instancji. Provisioning zarządza wyłącznie zasobami per aplikacja i środowisko.

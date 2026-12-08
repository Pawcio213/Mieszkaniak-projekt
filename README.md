# Mieszkaniak

Lokalna aplikacja .NET MAUI (.NET 9): zapytanie tekstowe → do pięciu aktualnych
ofert z Otodom i OLX. OpenAI wyszukuje w internecie, analizuje dane i dostępne
zdjęcia. Bez własnego serwera, bazy danych i katalogu ogłoszeń.

## Szybki test na Windows

1. Wymagane: Windows x64, .NET SDK 9 i workload `maui-windows`.
   Instalacja workloadu: `dotnet workload install maui-windows`.
2. Uruchom `TEST.bat` w katalogu repozytorium. Skrypt sprawdzi kod, zbuduje
   aplikację w konfiguracji Release i otworzy okno.
3. Wpisz wymagania z miastem oraz własny klucz OpenAI API w zamaskowane pole.
4. Naciśnij „Znajdź mieszkanie”. Zdjęcie otwiera galerię, a tytuł karty lub
   przycisk „Otwórz ogłoszenie” otwierają ogłoszenie w przeglądarce.

Klucz pozostaje w pamięci procesu do zamknięcia aplikacji. Nie zapisujemy go
na dysku. Wyszukiwanie korzysta z płatnego API; wymaga dostępu do modelu i
narzędzia web search na koncie użytkownika. Pierwsza kompilacja pobiera pakiety
NuGet i może trwać dłużej.

| Polecenie | Działanie |
|---|---|
| `TEST.bat` | Testy, lokalna kompilacja i uruchomienie aplikacji |
| `TEST.bat -Mode tests` | 53 testy bez zapytań OpenAI i bez klucza |
| `TEST.bat -Mode api` | Test prawdziwego API; ukryte wpisanie klucza w konsoli, wynik jako JSON |
| `TEST.bat -Mode package` | Testy i lokalny ZIP `artifacts/Mieszkaniak-windows-x64.zip` |

Żaden tryb nie wykonuje Git push ani nie publikuje plików w internecie.
`dotnet publish` w skrypcie oznacza przygotowanie lokalnego folderu aplikacji.
Po pierwszym zbudowaniu można uruchamiać `artifacts/windows-x64/START.bat`
bez ponownej kompilacji. ZIP trzeba rozpakować w całości; nie wystarczy sam EXE.
Pakiet zawiera .NET i Windows App SDK, więc nie wymaga SDK na komputerze odbiorcy.
Log testów i kompilacji: `artifacts/test-build.log` (bez klucza i wyników live API).

## Interfejs i dane

Dwa ekrany: formularz zapytania i wyniki. Wyniki zawierają numer, zdjęcia,
tytuł, źródło z logo, najem, czynsz, potwierdzoną sumę, powierzchnię, ocenę
0–100 i krótkie uzasadnienie. Galeria działa jako nakładka na wyniki z przyciskami „Poprzednie” i „Następne”.
Interfejs jest w całości po polsku. Wyniki mają maksymalną szerokość 1240 DIPs;
na szerokim oknie zdjęcie znajduje się obok informacji, a na wąskim nad nimi.
Można anulować wyszukiwanie i wrócić do zapytania.

Kwoty są typu `decimal?`, w PLN. `null` oznacza brak danych, a nie zero.
`RentPlusCzynsz` oblicza serwis; interfejs nie zgaduje sumy i nie dolicza
czynszu drugi raz. Media mogą być dodatkowe — wyjaśnia to `PriceNote`.
`PriceThresholdInfo` i `TenantAdvice` zachowano w modelu jako opcjonalne pola
osoby 1, ale bieżący serwis ich nie wypełnia i nie stosuje stałych progów cenowych.

Zdjęcia są pobierane z galerii wybranej oferty (OLX/Otodom), a także z potwierdzonych
wyników wyszukiwania obrazów. Ogłoszenia zwracające HTTP 404/410 lub jawnie
oznaczone jako nieaktywne są pomijane. Brak zdjęć daje mały komunikat zastępczy
i ranking tekstowy. Jeżeli
znaleziono mniej niż pięć wiarygodnych trafień, aplikacja pokazuje mniej ofert
wraz z ostrzeżeniem. Dostępność lokalu trzeba potwierdzić na portalu.

## Kod

- `Projekt grupowy/Models/` — wspólny model karty i wynik z ostrzeżeniami.
- `Projekt grupowy/Services/` — Responses API, źródła, koszty, klucz sesji i nawigacja.
- `Projekt grupowy/ViewModels/`, strony XAML — formularz, wyniki i galeria.
- `Projekt grupowy/Controls/RemotePhotoView.cs` — pobieranie zdjęć i stan błędu.
- `Projekt grupowy/Resources/Images/` — logotypy i grafika zastępcza osoby 1.
- `tests/Services.Tests/`, `tests/UI.Tests/` — testy prawdziwych klas z kontrolowanym HTTP/nawigacją.

Domyślny model: `gpt-6.2-astra`. `OPENAI_MODEL` pozwala go zmienić, a
`OPENAI_API_KEY` jest opcjonalnym źródłem klucza, gdy pole w aplikacji jest puste.
Szczegóły integracji i ograniczeń: [zadanie osoby 2](docs/OSOBA_2.md).

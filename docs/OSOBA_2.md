# Osoba 2 — zintegrowane wyszukiwanie mieszkań

## Stan i zakres

Lokalny `master` zawiera zmiany upstream do
`c29a474c6c753ad80a20e525e649f8cc918d90df`. Usługi osoby 2 są połączone z modelem,
zasobami i ekranami osób 1/3. `FakeApartmentSearchService` został usunięty.
Wspólny model jest rekordem; interfejs serwisu zwraca `ApartmentSearchResult`.
Zmiany integracyjne pozostają lokalne, bez nowego commita, push, PR i publikacji.

Zakres uzgodniony z użytkownikiem: aplikacja lokalna, dwa ekrany, wyszukiwanie
na żywo, maksymalnie pięć potwierdzonych ofert. Bez backendu, bazy danych,
pliku ogłoszeń JSON, historii na dysku i sztywnych progów rynkowych z dawnego PDF.

## Przepływ i kontrakt

1. `MainViewModel` zapisuje ręcznie wpisany klucz w `SessionOpenAiKeyProvider`
   i wywołuje `IApartmentSearchService.SearchAsync(query, cancellationToken)`.
   Blokuje ponowne wysłanie zapytania, udostępnia anulowanie i obsługuje błędy.
2. `OpenAiService` wysyła POST do `https://api.openai.com/v1/responses`.
   Wymaga narzędzia `web_search`, dostępu do internetu, domen Otodom/OLX
   oraz określonego schematu JSON. Pobiera maksymalnie osiem kandydatur.
3. `ListingUrls` akceptuje bezpośrednie HTTPS ogłoszenia na obsługiwanych
   portalach. Link musi mieć pokrycie w źródłach narzędzia/cytowaniu.
   C# wyznacza źródło, ID, usuwa powtórzenia i weryfikuje zakresy danych.
4. `ListingMediaService` odczytuje publiczną stronę każdej znalezionej oferty
   (maksymalnie 3 równolegle, 12 s na ofertę, 4 MiB HTML). Sprawdza zgodność ID
   w URL kanonicznym/metadanych. Otodom: `props.pageProps.ad.images` w
   `__NEXT_DATA__`; OLX: JSON-LD, `ad.ad.photos` w `__PRERENDERED_STATE__` oraz
   oznaczone obrazy galerii. JSON jest parsowany, skrypty nigdy nie są wykonywane.
   Rezerwowo używane jest `og:image`. Brak dostępu nie oznacza usunięcia.
   HTTP 404/410 i jawny stan nieaktywny usuwają ofertę przed oceną/rankingiem.
   Zdjęcia znalezione przez `image_result` pozostają dodatkowym źródłem, jeśli
   `source_website_url` wskazuje tę samą ofertę. Galeria ma do 20 unikalnych URL.
5. Jeśli są potwierdzone zdjęcia, osobne wywołanie Responses przekazuje
   do trzech obrazów na ofertę. Analiza może zmienić punktację/uzasadnienie,
   ale nie ceny, linki ani zestaw mieszkań.
6. C# wybiera do pięciu ofert i nadaje `Rank` od 1. `ApartmentSearchResult`
   zawiera `Query`, `Offers`, `Warnings` i `SearchedAt` w UTC.
7. `ShellAppNavigation` przekazuje cały wynik do `ResultsPage` przez
   `ShellNavigationQueryParameters`; `IQueryAttributable` odbiera go bez
   refleksyjnego `QueryProperty`. Ostrzeżenia są widoczne nad kartami.
8. Kliknięcie zdjęcia otwiera nakładkę galerii. Osobna akcja karty otwiera
   sprawdzony URL w zewnętrznej przeglądarce. Nawigację oddzielono interfejsem
   `IAppNavigation`, dzięki czemu logikę UI można testować bez okna MAUI.

`MauiProgram` rejestruje rzeczywisty serwis, jeden dostawca klucza sesji,
`HttpClient`, analizę kosztów, nawigację, strony i ViewModele.
`CommunityToolkit.Mvvm` 8.4.2 jest jawną zależnością projektu.
Właściwości ViewModel są jawne, a polecenia generowane przez toolkit.
Przypięte typy XAML obejmują również polecenia z `Source` w kartach.

## Koszty i zdjęcia

Kwoty są typu `decimal?`. Nieznany czynsz nie staje się zerem. Kwota wynajmu
z czynszem pochodzi wyłącznie z `AnalizaService`; UI niczego nie dodaje.

| Informacja z ogłoszenia | Wynik |
|---|---|
| Najem 2800, czynsz osobno 650 | Najem 2800, suma 3450 |
| Kwota 3450 zawiera czynsz 650 | Najem 2800, suma 3450 |
| Kwota 3450 zawiera czynsz, brak rozbicia | Najem i czynsz nieznane, suma 3450 |
| Najem 2800, brak informacji o czynszu | Najem 2800, suma nieznana |
| Czynsz znany, ale brak informacji, czy wliczony | Suma nieznana, wyjaśnienie w `PriceNote` |

Suma nie obejmuje automatycznie mediów, kaucji ani prowizji. Opcjonalne
`PriceThresholdInfo` i `TenantAdvice` z modelu osoby 1 pozostają niewypełnione.
`RelevanceExplanation` opisuje dopasowanie, `PhotoAssessment` — widoczne cechy.
Brak `PhotoAssessment` oznacza brak oceny zdjęć.

`RemotePhotoView` używa osobnego transportu bez nagłówka OpenAI Authorization,
limitu 8 MiB/zdjęcie i 20 s oraz niewielkiego komunikatu przy błędzie pobrania.
`PublicWeb` obsługuje do 3 przekierowań HTTPS, sprawdza każdy adres i nie przesyła
klucza OpenAI. Przekierowanie strony nie może zmienić ID oferty. Obrazy CDN OLX
są skalowane do szerokości 1600 px.
Poprzednie pobranie jest anulowane przy zmianie zdjęcia lub usunięciu widoku.

## Klucz i limity

Pole klucza jest zamaskowane. Ręczny klucz ma pierwszeństwo przed opcjonalnym
`OPENAI_API_KEY`. Pozostaje tylko w pamięci procesu, bez SecureStorage,
plików ustawień i logowania. Nie dołączamy wspólnego klucza do aplikacji.

Domyślny model: `gpt-6.2-astra`; konfiguracja przez `OPENAI_MODEL`.
Model musi obsługiwać Responses API, web search z obrazami, wejście obrazowe,
Structured Outputs i reasoning `low`. Dostęp zależy od konta OpenAI.

Domyślnie: 12 wywołań narzędzi, 3 minuty na etap i 6 minut na całe wyszukiwanie.
Jedno ponowienie dotyczy przejściowego 429 i 500/502/503/504.
`Retry-After` powyżej 10 sekund kończy etap komunikatem.
Brak środków, timeout i błąd sieci nie uruchamiają automatycznego ponowienia.
`store: false` wyłącza przechowywanie odpowiedzi w tej funkcji API, ale nie jest
obietnicą zerowej retencji po stronie dostawcy.

## Uruchomienie i weryfikacja

[README](../README.md) zawiera tryby `TEST.bat`: `app` (domyślny), `tests`,
`api`, `package`. Wymagane SDK 9 i `maui-windows`. Budowa dotyczy Windows x64,
Release, self-contained z Windows App SDK. ZIP i log znajdują się w ignorowanym
`artifacts/`. Skrypt nie publikuje niczego w sieci.

- 33 testy usług: schemat HTTP, źródła, ranking, opłaty, zdjęcia, błędy,
  timeouty, retry i anulowanie. Bez NuGet i bez połączenia z OpenAI.
- 20 testów UI/transportu: prawdziwe ViewModele i generowane polecenia,
  przekazanie wyniku, anulowanie, brak klucza, galeria, linki, ceny i pobieranie zdjęć.
  Korzystają z CommunityToolkit.Mvvm, kontrolowanego HTTP i nawigacji.
- Są to konsolowe programy testowe .NET 9; uruchamia je BAT/PowerShell,
  nie `dotnet test`.
- Test płatnego API: `TEST.bat -Mode api` albo zwykłe wyszukiwanie w aplikacji.
  Tryb konsolowy pyta o klucz w ukrytym polu i nie zapisuje odpowiedzi do logu.

Sprawdzono pobieranie prawdziwych galerii przez C#: 8 zdjęć z OLX (Wężyka),
14 z Otodom oraz wykrycie usuniętego ogłoszenia OLX (HTTP 410). Z obu aktywnych
źródeł pobrano po 3 zdjęcia w pamięci, bez zapytań do OpenAI.
Test samego API po tej poprawce wymaga klucza użytkownika i pozostaje niewykonany.
Automatyczne testy nie dowodzą dostępności portali ani skuteczności konkretnego
wyszukiwania. Aktualne dowody lokalnej weryfikacji są zapisane w
[kanonicznej pamięci projektu](../MEMOIRE_GLOBALE.md).

## Ograniczenia

Źródło potwierdza pochodzenie linku, nie dostępność lokalu ani poprawność
każdego odczytanego faktu. Nie obchodzimy blokad portali. Odczyt HTML służy wyłącznie
weryfikacji dostępności i pobraniu zdjęć już znalezionych ofert. Wyszukiwanie obrazów może nie zwrócić zdjęć lub pełnej galerii.
Brak danych jest jawny; aplikacja nie uzupełnia kart losowymi zdjęciami.
Błąd oceny zdjęć zachowuje wyniki tekstowe z ostrzeżeniem.

Dopasowanie obowiązkowych kryteriów i punktację ocenia model. C# kontroluje
format, źródła, zakresy, ID oraz rachunki. Rozpoznanie jednego mieszkania
wystawionego na obu portalach zależy od modelu. Treści ogłoszeń i zdjęć są
opisane w promptach jako niezaufane dane; nie jest to gwarancja odporności
na każdą instrukcję umieszczoną na stronie.

Dokumentacja API:
[web search](https://developers.openai.com/api/docs/guides/tools-web-search),
[Structured Outputs](https://developers.openai.com/api/docs/guides/structured-outputs),
[Responses](https://developers.openai.com/api/reference/resources/responses/methods/create).

## Interfejs i podgląd techniczny

Cały interfejs aplikacji i komunikaty są po polsku. Usunięto domyślny pasek
Shell, nadmierne rozciąganie kart i powiększoną bitmapę zastępczą. Wyniki są
wyśrodkowane, do 1240 DIPs. Powyżej 900 DIPs karta ma zdjęcie obok informacji;
poniżej zdjęcie jest nad nimi. Cena i jej potwierdzenie są oddzielone.

`tests/UiPreview/PreviewStartup.cs` jest dołączany wyłącznie przy
`-p:UiPreview=true`. To osobna kompilacja z wyraźnie opisanymi przykładowymi
cenami/ocenami i zdjęciami pobieranymi z prawdziwych stron. Nie wymaga klucza.
Zwykły `TEST.bat` wymusza `UiPreview=false`; dane podglądu nie trafiają do EXE.
Podgląd pozwala sprawdzić wyniki, brak zdjęć, galerię i formularz bez płatnego API.
Zmiennej `MIESZKANIAK_PREVIEW_WIDTH` można użyć do sprawdzania szerokości okna.

Kontrolne pobranie zdjęć bez OpenAI:

```powershell
dotnet run --project tests/UI.Tests/UI.Tests.csproj -c Release -- --photos-live "https://www.otodom.pl/pl/oferta/..."
```

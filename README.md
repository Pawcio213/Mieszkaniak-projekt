# Mieszkaniak

Aplikacja .NET MAUI (net9.0), która na podstawie wymagań użytkownika
wyszukuje przez GPT ogłoszenia mieszkań i pokazuje maksymalnie 5 najlepiej
dopasowanych ofert. Dwa ekrany: formularz zapytania i wyniki.

## Struktura
- `Models/ApartmentOffer.cs` – wspólny model ogłoszenia
- `Services/` – komunikacja z OpenAI, wyszukiwanie, obliczenia (osoba 2)
- `ViewModels/` i widoki – interfejs (osoba 3)
- `Resources/Images/` – logotypy źródeł i grafika zastępcza

## Model ApartmentOffer
Kwoty w PLN jako `decimal?`. `null` = wartość nieznana (nie 0).
`Czynsz = 0` = potwierdzony brak czynszu administracyjnego.
`RentPlusCzynsz` oblicza serwis, model niczego nie liczy.
Dodatkowe informacje o opłatach trafiają do `PriceNote`.
`PriceThresholdInfo` – porównanie ceny z progiem rynkowym (element „co to znaczy”). Wypełnia serwis (GPT), `null` = brak analizy.
`TenantAdvice` – krótka rada dla mieszkańca (element „co to znaczy”). Wypełnia serwis (GPT), `null` = brak.
`PhotoUrls` – pierwsze zdjęcie jest głównym.

## Źródła i logotypy
| SourceKey | Plik |
|---|---|
| `otodom` | `source_otodom.png` |
| `olx` | `source_olx.png` |
| pozostałe | `source_default.png` |
| brak zdjęcia | `photo_placeholder.png` |

## Uruchomienie
Visual Studio 2022 z workloadem .NET MAUI, otwórz `Projekt grupowy.sln`.

## Zasady
Brak lokalnej bazy, `ogloszenia.json` i cache. Wyniki trzymane w pamięci.
Klucza API OpenAI nie commitujemy do repozytorium.
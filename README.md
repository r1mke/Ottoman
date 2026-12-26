<p align="center">
  <picture><source media="(prefers-color-scheme: dark)" srcset="apps/packages/ottoman_core/assets/logo/logo_vertical_white.png"><img src="apps/packages/ottoman_core/assets/logo/logo_vertical_black.png" alt="Ottoman" width="200"></picture>
</p>

# Ottoman

Barbershop management system: appointment booking, a webshop with card payments, reviews and recommendations, notifications and reports. Built as a university project at the Faculty of Information Technologies in Mostar.

**ASP.NET Core (.NET 10) · EF Core · SQL Server · RabbitMQ · Stripe · Flutter (Windows and Android) · Docker**

> The user interface is in Bosnian. Names and orders in the screenshots are demo data.
> Upute za pokretanje na bosanskom: [Brzi početak](#brzi-početak).

## Desktop app (administrators and staff)

| Business overview | Appointments |
|---|---|
| ![Overview with revenue and appointment figures](.github/images/desktop-overview.png) | ![List of appointments with statuses](.github/images/desktop-appointments.png) |
| **Orders** | **Reports** |
| ![List of webshop orders](.github/images/desktop-orders.png) | ![Report of services by quantity and revenue](.github/images/desktop-reports.png) |

- Confirm, reject, move and cancel appointments
- Manage services, products, stock, brands, employees, working hours and time off
- Track revenue and export reports
- Moderate reviews, send announcements and search the activity log

## Mobile app (clients and staff)

| Choose a barber | Choose services | Pick a date | Webshop | Product and similar items |
|---|---|---|---|---|
| ![Barbers with ratings](.github/images/mobile-barbers.png) | ![Services with prices](.github/images/mobile-services.png) | ![Calendar with available dates](.github/images/mobile-calendar.png) | ![Products on sale](.github/images/mobile-shop.png) | ![Product page with reviews and similar products](.github/images/mobile-product.png) |

- Book, move or cancel an appointment; only free slots are offered
- Order products for pickup or delivery, paying by card or in cash
- Review services, products and barbers
- Get reminders and recommendations based on previous visits and purchases

## Architecture

```mermaid
flowchart LR
    D[Flutter desktop] --> API[ASP.NET Core API]
    M[Flutter mobile] --> API
    API --> DB[(SQL Server)]
    API <--> S[Stripe]
    API -- outbox --> Q[[RabbitMQ]]
    Q --> W[Worker]
    W --> N[E-mail, in-app and push notifications]
```

- **Reliable messaging:** events are saved to an outbox table in the same transaction as the change, then published to RabbitMQ. The worker retries failed messages and moves the rest to a dead-letter queue.
- **Payments:** the server confirms card payments with Stripe, through a webhook and a direct check.
- **Recommendations:** content-based (TF-IDF) with time decay, explained in [`recommender-dokumentacija.md`](recommender-dokumentacija.md).
- **Security:** JWT authentication, role-based access, account lockout and rate limiting.

---

# Dokumentacija (bosanski)

Sistem za upravljanje barbershopom: rezervacije termina, webshop proizvoda s plaćanjem karticom, recenzije i preporuke, obavijesti i podsjetnici, izvještaji.

- **Backend:** ASP.NET Core (.NET 10), EF Core + SQL Server, ASP.NET Identity + JWT, RabbitMQ, Stripe. API upisuje događaje u outbox tabelu u istoj transakciji kao i promjenu, pa ih sam objavljuje na RabbitMQ (jedna konekcija, potvrde brokera); worker ih troši (e-mail, obavijesti, push) s ponovnim pokušajima i dead-letter redom.
- **Klijenti:** Flutter desktop (admin) i Flutter mobile (klijent / zaposlenik), zajednički paket `apps/packages/ottoman_core`.

Dokumentacija preporuka: [`recommender-dokumentacija.md`](recommender-dokumentacija.md).

## Brzi početak

Konfiguracija je u `deploy/.env`. U repozitoriju je umjesto njega `deploy/.env-tajne.zip` (upute fakulteta): **raspakujte ga lozinkom sa DL sistema tako da `.env` bude u istom folderu, `deploy/.env`**, pa pokrenite:

```bash
# 1) deploy/.env-tajne.zip -> raspakovati lozinkom sa DL-a u deploy/.env (ZIP sadrži jednu datoteku, .env)
# (bez zipa: cp deploy/.env.example deploy/.env i popuniti vrijednosti; Stripe, Cloudinary i Firebase ključevi su opcionalni)
docker compose -f deploy/docker-compose.yml --env-file deploy/.env up -d --build
```

Prvi start sam primjenjuje migracije i puni demo podatke (oko pola minute), pa se može prijaviti odmah (vidi "Pristupni podaci" ispod). Aplikacije (exe i APK) su u GitHub Releaseu, u zipu `fit-build-GGGG-MM-DD.zip`.

| Servis | Adresa |
|---|---|
| API (Scalar docs u Development) | http://localhost:5080/scalar/v1 |
| Health | http://localhost:5080/health/ready |
| RabbitMQ management | http://localhost:15672 |
| Mailpit (razvojni inbox za mailove) | http://localhost:8025 |

Bez `ASPNETCORE_ENVIRONMENT` u `deploy/.env` compose pokreće API u **Production** okruženju bez demo podataka (`SEED_DEMO_DATA` je podrazumijevano `false`); `.env.example` zato za lokalni demo postavlja `ASPNETCORE_ENVIRONMENT=Development` i `SEED_DEMO_DATA=true`. SQL Server, RabbitMQ (i management) i Mailpit slušaju samo na `127.0.0.1`; API (port 5080) je dostupan i drugim uređajima u mreži (telefon).

### Pristupni podaci za testiranje

Prema predlošku iz uputa (polje za prijavu prima korisničko ime ili email, bez obzira na velika i mala slova; ovi računi postoje samo uz demo podatke, `Seed__DemoData=true`):

| Kontekst | Korisničko ime | Lozinka |
|---|---|---|
| Desktop verzija | `desktop` | `test` |
| Mobilna verzija | `mobile` | `test` |
| Više korisničkih uloga | `employee` | `test` |

Korisničko ime je naziv uloge: `desktop` je administrator (uloga `Admin`, desktop aplikacija), `mobile` je klijent (uloga `Client`, mobilna aplikacija), a `employee` je demo frizer Adin (uloga `Employee`, obje aplikacije), pa je i njegova lozinka za ovaj račun `test`. Lozinka `test` je namjerno ispod pravila jačine i postoji samo za ove seedane demo račune; registracija i promjena lozinke i dalje traže jaku lozinku. Ostali demo računi:

Vrijednosti iz `deploy/.env.example` (lokalni demo, `SEED_DEMO_DATA=true`). Ako `deploy/.env` postavlja druge lozinke, vrijede te.

| Uloga | Aplikacija | Korisničko ime (e-mail) | Lozinka |
|---|---|---|---|
| Administrator | desktop | `admin@ottoman.local` | `ChangeMe_Admin1!` |
| Zaposlenik (frizer) | mobile (i desktop) | `kerim@ottoman.local`, `tarik@ottoman.local` | `Test123!` |
| Klijent | mobile | `klijent@ottoman.local` | `Test123!` |

To su razvojne vrijednosti (`SEED_ADMIN_PASSWORD`, `SEED_DEMO_PASSWORD`); u produkciji API odbija start s demo podacima ili lozinkom iz primjera.

Stvarne vrijednosti `.env` datoteke isporučuju se odvojeno, u arhivi `.env-tajne.zip` (lozinka arhive se šalje zasebno); u repozitoriju je samo `deploy/.env.example`. Probna kartica za Stripe sandbox: `4242 4242 4242 4242`, bilo koji budući datum i CVC.

Nakon 5 pogrešnih lozinki nalog se zaključava na 15 minuta, a registracija, prijava i reset lozinke imaju ograničenja po IP adresi (`RATE_*` u `deploy/.env.example`). Ako se to desi pri testiranju, sačekajte ili ponovo pokrenite API (brojači po IP adresi se tada poništavaju).

### Testni podaci

Pri prvom pokretanju na praznoj bazi (uz `SEED_DEMO_DATA=true`) migracije i seed sami pripreme sve što treba za testiranje, bez ručnih koraka: katalog (preko 300 proizvoda sa slikama, brendovi, kategorije, usluge, galerija), 20 gradova, 3 uposlenika s radnim vremenom i najavljenim odsustvima, 22 klijenta, tri mjeseca termina, 70 narudžbi (dio s dostavom), ocjene, novosti i obavijesti. Račun `mobile` ima vlastite termine, narudžbe i obavijesti. Datumi se računaju u odnosu na dan pokretanja. Postojeća baza se ne dopunjava; za svježe podatke: `docker compose -f deploy/docker-compose.yml --env-file deploy/.env down -v` pa ponovo `up`.

### Konfiguracija (`deploy/.env`)

Sve postavke su u jednoj datoteci, `deploy/.env` (nije u gitu; uz predaju stiže u `.env-tajne.zip`, predložak je `deploy/.env.example`). Nijedna tajna nije u kodu ni u `appsettings.json`.

| Grupa | Varijable |
|---|---|
| Baza | `MSSQL_SA_PASSWORD` (connection string se sastavlja u `docker-compose.yml`) |
| RabbitMQ | `RABBITMQ_HOST`, `RABBITMQ_PORT`, `RABBITMQ_USER`, `RABBITMQ_PASSWORD` |
| SMTP | `SMTP_HOST`, `SMTP_PORT`, `SMTP_USER`, `SMTP_PASSWORD`, `SMTP_SECURITY` (StartTls ili SslOnConnect), `SMTP_FROM`; zadano je lokalni Mailpit na http://localhost:8025 |
| JWT | `JWT_SIGNING_KEY` |
| Stripe (test) | `STRIPE_SECRET_KEY`, `STRIPE_PUBLISHABLE_KEY`, `STRIPE_WEBHOOK_SECRET` |
| Slike | `CLOUDINARY_CLOUD_NAME`, `CLOUDINARY_API_KEY`, `CLOUDINARY_API_SECRET` |
| Push | `FIREBASE_SERVICE_ACCOUNT_JSON` |
| Ostalo | `DP_KEY_ENCRYPTION_SECRET`, `ASPNETCORE_ENVIRONMENT`, `SEED_*` |

Putanja do API-ja ulazi u aplikacije pri buildu (`--dart-define=API_BASE_URL=...`), vidi `tools/package-release.ps1`.

### Plaćanje karticom (Stripe)

U `deploy/.env` postavite `STRIPE_SECRET_KEY`, `STRIPE_PUBLISHABLE_KEY` i `STRIPE_WEBHOOK_SECRET`. Lokalno se webhook secret dobije s `stripe listen --api-key <sk_test_...> --print-secret`, a događaji se proslijede s `stripe listen --forward-to localhost:5080/api/v1/payments/webhook`. Bez ključeva narudžba karticom se ne može platiti (ostaje plaćanje pri preuzimanju). Aplikacije dobijaju publishable ključ od API-ja (`GET /api/v1/payments/config`), nije ugrađen u build. Nakon uspješnog plaćanja mobilna aplikacija poziva `POST /api/v1/orders/{id}/confirm-payment`: server sam pita Stripe za PaymentIntent (status, iznos, valuta, narudžba) i zaključuje narudžbu istim idempotentnim putem kao webhook, pa plaćanje radi i bez `stripe listen`; webhook ostaje kao drugi, nezavisni put (i za povrat novca).

### Kontakt podaci korisnika

Svaki nalog (klijent, uposlenik, administrator) ima obavezan broj telefona, adresu i grad; grad se bira iz iste liste kao za dostavu i vezan je stranim ključem. Traže se pri registraciji, u profilu i pri dodavanju uposlenika. Pri dostavi klijent bira „Podaci s profila” ili „Drugi podaci”. Registraciona forma dobija listu gradova preko `GET /api/v1/auth/register/cities` (samo nazivi, bez prijave). Nalozi napravljeni prije ovog pravila dobijaju prvi grad sa liste, a adresu dopunjavaju pri sljedećoj izmjeni profila.

### Narudžbe: preuzimanje ili dostava

Klijent pri narudžbi bira preuzimanje u salonu (`"fulfilment": "Pickup"`) ili dostavu (`"Delivery"`). Za dostavu su obavezni adresa, grad i broj telefona; čuvaju se uz narudžbu i administrator ih vidi u pregledu narudžbi. Grad se bira iz liste (tabela `Cities`, strani ključ na narudžbi); administrator listu uređuje na desktopu (Narudžbe → „Gradovi za dostavu”), a grad koji koriste korisnici ili narudžbe ne može se obrisati. Plaća se karticom unaprijed ili pri preuzimanju odnosno dostavi.

### Kategorije usluga

Svaka usluga pripada jednoj ili više kategorija (demo podaci: Šišanje, Brada, Masaža; „Šišanje & brada” je u prve dvije). U jednom terminu može biti **najviše jedna usluga iz svake kategorije**: aplikacije pri izboru druge usluge iste kategorije zamijene prethodnu, a server takvu kombinaciju odbija. Usluga bez kategorije kombinuje se sa svime. Administrator dodaje, preimenuje i briše kategorije iz obrasca usluge (desktop: Usluge → dodaj ili uredi → „Uredi kategorije”); kategorija koju koriste usluge ne može se obrisati.

### Prebacivanje termina na drugog frizera

Administrator pri pomjeranju termina bira i frizera. Nude se samo aktivni frizeri koji rade sve usluge iz termina i samo njihova slobodna vremena (server to ponovo provjerava), uz prečicu „Zadrži isti termin” kada je novi frizer tada slobodan. Isti prozor koristi se kada deaktivaciju ili brisanje uposlenika blokiraju budući termini. Klijent, novi i dosadašnji frizer dobijaju obavijest. Klijent pri pomjeranju svog termina može odabrati i drugog frizera (isti uslovi: aktivan, radi sve usluge iz termina, slobodno vrijeme), ali ne može mijenjati usluge; obavijest dobijaju klijent te novi i raniji frizer.

### Promjena emaila i obavijesti o računu

Klijent sam mijenja email adresu (Profil → „Promijeni email”, uz trenutnu lozinku): jednokratni kod od 6 cifara stiže na NOVU adresu i tek kad se unese u aplikaciji adresa se mijenja (kod važi 5 minuta, najviše 5 pogrešnih pokušaja, vezan je za tu adresu i iskoristi se jednom; u bazi se čuva samo hash); adresu uposlenika mijenja samo administrator. O promjeni emaila obavijest ide na staru i novu adresu, a o promjeni lozinke (sam, kodom za resetovanje ili od strane administratora) na adresu računa.

### Brisanje uposlenika

Uposlenik se briše logički (`DeletedAtUtc`): nestaje iz aplikacija, ne može se prijaviti ni rezervisati, a stari termini, recenzije i izvještaji zadržavaju njegovo ime. Brisanje se odbija dok ima buduće termine. Njegova email adresa se oslobađa (čuva se samo uz obrisani profil), pa se ista osoba može registrovati kao klijent ili biti dodana kao novi uposlenik; to je nov račun bez stare historije, a na stari se više ne može prijaviti. Privremeno nedostupan uposlenik se deaktivira, ne briše.

### Pokretanje aplikacija

```bash
cd apps/ottoman_desktop && flutter run -d windows
cd apps/ottoman_mobile  && flutter run                 # emulator: API na http://10.0.2.2:5080
cd apps/ottoman_mobile  && flutter run --dart-define=API_BASE_URL=http://<IP računara>:5080   # pravi telefon
cd apps/ottoman_mobile  && flutter build apk --release --dart-define=API_BASE_URL=http://<IP računara>:5080
#   -> apps/ottoman_mobile/build/app/outputs/flutter-apk/app-release.apk (bez API_BASE_URL: emulator, http://10.0.2.2:5080)
cd apps/ottoman_desktop && flutter build windows --release   # -> build/windows/x64/runner/Release/
```

### Paket za predaju (release)

`tools/package-release.ps1` radi `flutter clean` i release build oba klijenta i pakuje ih u **jednu** zip datoteku `dist/fit-build-GGGG-MM-DD.zip` (mapa `dist/` je u `.gitignore`), u rasporedu koji traže upute fakulteta:

```powershell
powershell -ExecutionPolicy Bypass -File tools\package-release.ps1                      # emulator: API na http://10.0.2.2:5080
powershell -ExecutionPolicy Bypass -File tools\package-release.ps1 -ApiBaseUrl http://<IP računara>:5080   # pravi telefon
```

- `-ApiBaseUrl` (podrazumijevano `http://10.0.2.2:5080`, adresa računara iz Android emulatora) ugrađuje se u APK, a `-DesktopApiBaseUrl` (podrazumijevano `http://localhost:5080`) u Windows aplikaciju (`--dart-define=API_BASE_URL`); u skripti nema nijedne ugrađene IP adrese lokalne mreže. `-PackageOnly` samo pakuje već izgrađene verzije.
- Sadržaj zipa: `ottoman_mobile/build/app/outputs/flutter-apk/app-release.apk` i `ottoman_desktop/build/windows/x64/runner/Release/` (exe sa DLL-ovima; `msvcp140.dll`, `vcruntime140.dll` i `vcruntime140_1.dll` se kopiraju iz sistema pored exe-a kad postoje, pa aplikacija radi i na računaru bez Visual C++ paketa). U zip ne ulazi nikakav `.env`. Taj zip se šalje kao jedini asset GitHub Releasea.
- Release APK je potpisan debug ključem (dovoljno za predaju i probu, ne za objavu u prodavnici) i dopušta `http://` saobraćaj (`usesCleartextTraffic` u `AndroidManifest.xml`), jer demo API radi bez TLS-a na lokalnoj mreži; iza HTTPS-a treba ukloniti taj atribut.
- `flutter build apk --release` pokreće "vital" lint release varijante, koji bez interneta (ili iza restriktivnog proxyja) pada na Stripe SDK-u. Zato je u `apps/ottoman_mobile/android/app/build.gradle.kts` za release izgradnje isključeno `lint { checkReleaseBuilds = false }`; ako i dalje pada, pokrenite izgradnju jednom s internetom ili koristite debug APK (`flutter build apk --debug`).

### Slike (Cloudinary)

Slike (proizvodi, usluge, frizeri, galerija, logo, novosti) čuvaju se na Cloudinaryju. U `deploy/.env` postavite `CLOUDINARY_CLOUD_NAME`, `CLOUDINARY_API_KEY` i `CLOUDINARY_API_SECRET`. Bez njih API provjerava upload (vrsta i veličina), ali sliku nigdje ne sprema, pa demo podaci i nove stavke ostaju bez slika (aplikacije tada prikazuju ikonu ili inicijale). Demo podaci (`Seed__DemoData=true`) dolaze sa stvarnim katalogom salona (7 kategorija, 18 brendova, oko 330 proizvoda sa slikama, usluge, galerija, početna stranica shopa i profil salona; datoteka `src/Ottoman.Infrastructure/Seeding/SeedData/catalog.json`, ugrađena u `Ottoman.Infrastructure`) te sa izmišljenim klijentima i njihovom historijom (termini, narudžbe, recenzije), tako da izvještaji, preporuke i recenzije imaju šta prikazati na svježoj bazi. Seed ne šalje nijednu sliku: sprema samo ključeve slika koji pokazuju na autorov Cloudinary račun, pa se slike pojave čim se postave Cloudinary postavke iz `.env` datoteke u priloženom ZIP-u; bez njih aplikacije rade i prikazuju prazne zamjenske slike. Seed je idempotentan (drugo pokretanje ne dodaje ništa) i ne prepisuje ono što je admin izmijenio.

### Push obavijesti (Firebase, opcionalno)

Push je dodatak: obavijesti u aplikaciji i mailovi rade i bez njega. Za push trebaju dvije stvari: `apps/ottoman_mobile/android/app/google-services.json` (Firebase konfiguracija aplikacije; bez nje se aplikacija normalno builda i radi, samo bez pusha) i `FIREBASE_SERVICE_ACCOUNT_JSON` u `deploy/.env` za worker (bez njega se push ne šalje, samo se zabilježi u memoriji). Obje datoteke su izvan gita.

## Razvoj

```bash
dotnet build Ottoman.slnx
dotnet test Ottoman.slnx          # integracijski testovi traže Docker (Testcontainers)
dotnet format Ottoman.slnx --verify-no-changes
```

Flutter: `cd apps/<app> && flutter pub get && flutter analyze && flutter test`.


## Produkcija — šta provjeriti

- API odbija start (`StartupGuards`) ako je `Jwt__SigningKey` primjer iz `.env.example`, ako je `Seed__DemoData=true` ili je admin lozinka placeholder.
- Iza reverse proxyja navedite pouzdane adrese u `Proxy:KnownProxies` (inače su rate limiti po IP-u beskorisni) i terminirajte TLS na proxyju.
- Dodajte pravi SMTP (`SMTP_HOST`, `SMTP_USER`, `SMTP_PASSWORD`, `SMTP_FROM`) i produkcijski Stripe webhook endpoint (njegov `whsec_`).
- QuestPDF (PDF izvoz) koristi Community licencu: besplatno za organizacije do 1 M USD godišnjeg prihoda.

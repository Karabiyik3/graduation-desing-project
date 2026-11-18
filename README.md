# Graduation Design Project - Yusuf Backend

Yusuf'un S02-S08 ve S10 backend/veritabanı çalışma alanı. Tek ASP.NET Core host kullanılır. Uygulama VS Code içinden yerelde çalıştırılır. Uzak depo: [Karabiyik3/graduation-desing-project](https://github.com/Karabiyik3/graduation-desing-project).

Bu ilk değişiklik **B00 başlangıç aşamasını tamamlar**: solution derlendi, 16/16 test geçti ve VS Code F5 ile API yerel adreste başlatıldı. ERP iş modülleri, veritabanı tabloları ve giriş doğrulaması henüz uygulanmadı. Arda'nın frontend'i ve Cem'in S09/AI modülü bu çalışmanın dışında.

## VS Code'da başlatma

1. VS Code'da **File > Open Workspace from File** ile `YusufErp.code-workspace` dosyasını aç.
2. Soldaki **Run and Debug** bölümüne gir.
3. **Yusuf ERP - Backend (B00)** seçiliyken yeşil **Start Debugging** düğmesine bas; F5 de aynı işi yapar.
4. Backend önce derlenir ve başlangıç testleri çalışır; testler başarılıysa VS Code'un altındaki terminalde `http://127.0.0.1:5080` adresinde çalışır. Durdurmak için debug araç çubuğundaki kırmızı kareyi kullan.

Bu aşamada bir web ekranı yoktur; kök adresin 404 dönmesi normaldir. `GET /health/live` API sürecini kontrol eder. `GET /health/ready` B01/B02 tamamlanana kadar bilerek 503 döner. Geliştirme ortamındaki `GET /openapi/v1.json` mevcut API sözleşmesini verir.

.NET **10.0.300** SDK ve Microsoft C# Dev Kit gerekir; bunlar bu bilgisayarda mevcut. VS Code eklenti tavsiyesi proje içinde kayıtlıdır. Mac'teki derleme görevinde kurulu SDK'nın standart yolu kullanılır.

## Test ve yerel servis görevleri

VS Code'da **Terminal > Run Task** menüsünden seç:

| Görev | İşlev |
|---|---|
| Backend: dogrula | Derleme ve testleri sırayla çalıştırır; F5 bu görevi kullanır |
| Backend: derle | Solution'ı derler |
| Backend: test et | API başlangıç/hata sözleşmesi ve sayfalama testlerini çalıştırır |
| Yerel: kurulum durumunu kontrol et | .NET, Docker ve Supabase CLI durumunu denetler |
| Yerel: Supabase CLI hazirla | Sabitlenmiş CLI'yi resmi GitHub sürümünden indirir ve SHA-256 doğrular |
| Yerel: Supabase baslat | Docker hazırsa yalnızca bilgisayardan erişilen yerel servisleri başlatır |
| Yerel: Supabase durdur | Veri silen reset kullanmadan servisleri durdurur |

İlk paket/CLI/konteyner indirmelerinde internet gerekir. Paketler ve imajlar hazırlandıktan sonra bulut hesabına veya yayına ihtiyaç yoktur. Docker motoru arka planda çalışır; proje görevleri VS Code'dan yönetilir. Docker henüz kurulu değil. B00 backend'i Docker'dan bağımsız çalışabilir; Supabase görevleri Docker kurulmadan başarılı sayılmaz.

Supabase yalnızca yerel PostgreSQL ve yönetilen Auth altyapısı için hazırlanır. Data API, Studio, Storage, Realtime, Analytics ve Edge Runtime kapalıdır. Başlangıçta hesap veya örnek veri üretilmez. ERP migration'ları B01'de EF Core/Npgsql ile eklenecektir. Bu yapılandırma, ERP veritabanı entegrasyonunun tamamlandığı anlamına gelmez.

## Kod düzeni ve çalışma durumu

- `backend/src/YusufErp.Api`: tek HTTP host, yapılandırma ve ortak API altyapısı.
- `backend/src/YusufErp.Contracts`: framework/ORM'den bağımsız ortak DTO'lar.
- `backend/modules`: Yusuf'a ait modüllerin sorumluluk sınırları; iş servisleri sonraki B adımlarında eklenecek.
- `backend/tests`: backend doğrulamaları.
- `supabase`: yerel servis ayarları; gerçek parola/anahtar içermez.
- `docs/API-CONVENTIONS.md`: hata, tarih ve liste sözleşmeleri.
- `docs/PROGRESS.md`: doğrulanan işler ve kalan bağımlılıklar.

Çalışmaya devam ederken önce `AGENTS.md` okunur. Referans RAD/SDD dosyaları bu repoya kopyalanmadı; orijinal belgeler değiştirilmedi. Kaynak konumları ve sürümleri ilerleme belgesinde belirtilir.

## Yerel ayarlar

Gerekirse API klasöründe, Git'in dışladığı `appsettings.Local.json` oluştur. B00'da zorunlu tek uygulama ayarı `Api:ServiceName` değeridir ve örnek `appsettings.json` içinde vardır. Boş veya 80 karakterden uzun değer başlangıcı durdurur. Ortam değişkeni `Api__ServiceName` de kullanılabilir. Veritabanı/Auth bağlantı bilgileri B01/B02'de doğrulanacaktır; bugün bağlanıyormuş gibi örnek secret eklenmedi.

ASP.NET Core/OpenAPI paketleri bu bilgisayardaki 10.0.8 runtime ile eşleştirilmiştir; bağımlılık kilit dosyaları sürümleri kaydeder. EF Core/Npgsql bu adımda eklenmedi.

Resmi başvurular: [ASP.NET Core OpenAPI](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/aspnetcore-openapi?view=aspnetcore-10.0), [VS Code C# çalıştırma ayarları](https://code.visualstudio.com/docs/csharp/debugger-settings), [Supabase yerel geliştirme](https://supabase.com/docs/guides/local-development), [Supabase CLI v3.0.0](https://github.com/supabase/cli/releases/tag/v3.0.0).

## Arda - Frontend

`frontend/` klasörü Arda'nın sorumluluğundaki web istemcisidir. React 19, TypeScript, Vite ve Tailwind CSS 4 kullanır.

### Çalıştırma

```bash
cd frontend
cp .env.example .env.local
npm install
npm run dev
```

Uygulama <http://localhost:3000> adresinde açılır. Üretim derlemesini ve tip kontrolünü `npm run build` çalıştırır.

### Çalışma modları

`VITE_DATA_MODE` değeri `frontend/.env.local` içinde ayarlanır. Gerçek anahtarlar bu dosyada kalır ve Git'e eklenmez.

| Mod | Davranış |
| --- | --- |
| `demo` (varsayılan) | Backend veya Supabase gerektirmez. Girişte **Demo** seçilir ve dokuz rolden biriyle devam edilir. Tüm veriler sentetiktir, sayfa yenilenince sıfırlanır. |
| `live` | Supabase ile e-posta ve şifreyle giriş yapar. ERP API uçları hazır olana kadar iş ekranları açılmaz, Demo butonu gösterilmez. `/api` istekleri `127.0.0.1:5080` adresine yönlendirilir. |

### Durum

- Ekranlar demo modunda sentetik veriyle çalışır, henüz gerçek ERP API'sine bağlı değildir.
- Demo modunda **Giriş Yap** kimseyi içeri almaz, kimlik doğrulamanın bağlı olmadığını bildirir.
- Canlı mod gerçek bir Supabase bağlantısıyla henüz doğrulanmadı. Kullanıcı adıyla giriş için backend desteği gerekir.
- Backend girişi bağlanırken değiştirilecek yer `frontend/src/pages/login.tsx` içindeki `authenticate` fonksiyonudur.

### Kod düzeni

- `frontend/src/pages`: ekranlar.
- `frontend/src/components`: uygulama yerleşimi ve ortak arayüz bileşenleri.
- `frontend/src/data`: roller, izinler, sentetik veri ve demo veri deposu.
- `frontend/src/hooks/use-auth.tsx`: demo ve canlı oturum yönetimi.
- `frontend/src/lib`: API istemcisi, Supabase bağlantısı, menü ve yardımcılar.

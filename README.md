# Graduation Design Project - Yusuf Backend

Yusuf'un S02–S08 ve S10 backend/veritabanı çalışma alanı. ASP.NET Core, EF Core/Npgsql ve yerel Supabase kullanılır. Proje yalnızca VS Code'dan çalıştırılır. Web istemcisi yerel ERP API’sine bağlanır. Cem’in S09/AI uygulaması ayrı geliştirilir.

Depo: [Karabiyik3/graduation-desing-project](https://github.com/Karabiyik3/graduation-desing-project). Gerçek doğrulama sonuçları ve kalan bağımlılıklar: [çalışma durumu](docs/PROGRESS.md).

## İlk kurulum

1. VS Code'da **File > Open Workspace from File** ile `Erp.code-workspace` dosyasını aç.
2. Docker Desktop açık olmalı. Mac'te **Settings > Resources > Network > Port binding behavior** ayarı **Localhost by default** olmalıdır. Başlatma görevi dış ağa açık bağlantı görürse servisleri veri silmeden durdurur.
3. **Terminal > Run Task… > Yerel: ilk kurulum** seç. Yerel Supabase, özel ayarlar, ERP migration'ı ve sentetik demo hesapları hazırlanır. Mevcut iş verisi resetlenmez.
4. **Run and Debug > Yusuf ERP - Backend** seçip **F5**'e bas. Yerel servis, derleme ve başlangıç/güvenlik testlerinden sonra Swagger açılır.

Yeni bir bilgisayarda .NET 10 SDK, C# Dev Kit, Docker Desktop ve Python 3 gerekir. macOS için **Yerel: Docker Desktop kur** görevi resmî uygulamayı hazırlar; ilk açılış ve lisans ekranını kullanıcı tamamlar.

## Siteyi VS Code’dan açma

İlk kurulumdan sonra **Terminal → Run Task… → Site: veritabanıyla başlat** görevini seç. Docker Desktop açıkken görev Supabase’i hazırlar, yerel API ve web sunucusunu başlatır. Node.js 20 ve npm gerekir. Adres [yerel ERP sitesi](http://127.0.0.1:3000). VS Code’dan görevi sonlandırmak bu görevin başlattığı API ve web sunucusunu kapatır.

VS Code’da `.local/demo-accounts.json` dosyasını aç. Seçtiğin rolün `Email` ve `Password` değerleriyle giriş yap. Menü ve veri erişimini ERP’nin döndürdüğü izinler belirler. Ekrandaki **Çıkış yap** düğmesiyle hesap değiştirebilirsin.

| Uçtan uca satın alma denemesi | Sitedeki işlem |
|---|---|
| Purchasing Officer | **İş Ortakları** ekranında bir tedarikçi oluştur. **Satın Alma** ekranında ürün, miktar ve fiyat girip siparişi kaydet. Siparişi seç ve **Onaya gönder**. |
| Manager | **Satın Alma** ekranında aynı numarayı seç. Karar ve gerekçe girip kaydet. |
| Warehouse Officer | **Mal kabulü ve teslimat** ekranında siparişi seç, depoyu ve miktarı girip mal kabulünü kaydet. **Stok Durumu** ekranını yenileyip miktarı kontrol et. |
| Accountant | **Faturalar** ekranında sipariş kaynağını açıp mal kabulünden fatura oluştur. **Ödemeler** ekranında faturayı seçip kasa ve tutar gir. Faturanın kalan bakiyesi güncellenir. |

Site yerel veritabanını kullanır. Her ekip üyesi kendi bilgisayarında başlattığında kendi kayıtlarını görür.

## Ekip olarak ortak veritabanında test

Bu profil sitenin ve .NET API’nin herkesin bilgisayarında VS Code’dan çalışmasını sağlar. Supabase Auth ve PostgreSQL ekip projesinde ortaktır. Ortak site [127.0.0.1:3002](http://127.0.0.1:3002) adresinde açılır. Docker yalnızca yerel profil için gerekir.

1. Proje sahibi, VS Code’da **Terminal → Run Task… → Ortak test: ilk kurulum** görevini bir kez çalıştırır. Projenin PostgreSQL parolasını ve [API Keys](https://supabase.com/dashboard/project/ntvpstjcdibnvocmetns/settings/api-keys) ekranındaki Secret key’i gizli alanlara girer. Görev ERP migration’ını, temel katalog kayıtlarını, sınırlı `erp_runtime` bağlantısını ve dokuz sentetik Auth hesabını hazırlar.
2. Her ekip üyesi bu dalı çeker ve `Erp.code-workspace` dosyasını açar. Proje sahibinden `.local/shared-runtime.secret` dosyasını özel kanaldan alıp kendi `.local` klasörüne koyar. Bu dosya .NET API’nin ortak test veritabanına erişimini sağlar.
3. **Ortak test: siteyi başlat** görevini seçer ve proje sahibinden aldığı ERP test e-postası/parolasıyla siteye girer. Proje sahibi hesapları kendi `.local/shared-demo-accounts.json` dosyasında bulur. Yerel test hesapları ayrı Supabase projesine aittir.
4. Proje sahibi site çalışırken **Ortak test: hesapları doğrula** görevini seçebilir. Görev dokuz Auth hesabının ERP karşılığını ve Manager rolünün İK detaylarında erişim reddini doğrular.

Ortak ortama yeni sentetik sipariş ve stok kayıtları girilebilir. Kurulum yeni test kataloğu ve hesapları oluşturur. Önceki yerel işlemler o bilgisayarın veritabanında kalır. Proje sahibinin PostgreSQL parolası ve Secret key’i ilk kurulum içindir. Ekip paylaşımında sınırlı bağlantı dosyası ve rolüne ait ERP hesap bilgileri kullanılır.

## Swagger ile deneme

Adres: **http://127.0.0.1:5080/swagger**.

1. `.local/demo-accounts.json` içinden deneyeceğin rolün sentetik hesabını bul. Bu özel dosya Git'e eklenmez.
2. **Identity > POST /api/development/token > Try it out** ile `email` ve `password` gönder.
3. Dönen `accessToken` değerini üstteki **Authorize** alanına yapıştır.
4. **GET /api/v1/me** ile rolünü kontrol et; sonra ilgili işleme **Try it out > Execute** ile istek gönder.

Her yeni yazma işleminde yeni `requestId` UUID'si kullan. Ağ hatası nedeniyle aynı isteği tekrar gönderirken kimliği koru. Düzenlemelerde son `version` değerini `expectedVersion` olarak gönder. Swagger ve yerel giriş yardımcısı yalnızca Development ortamında açıktır. Ayrıntılı akışlar: [backend kullanımı](docs/BACKEND-WORKFLOWS.md).

`/health/live` API sürecini, `/health/ready` şemayı, sınırlı uygulama hesabını ve yerel Auth erişimini kontrol eder. Eksik bağımlılıkta readiness `503` döner. 18 Kasım’da 68 backend testi geçti. Yerel web istemcisinin API bağlantısı Manager ve Accountant hesaplarıyla doğrulandı.

Normal ERP işlemleri hazırdır. AI asistanı, stok/nakit tahminleri, anomali uyarıları, belgeden satın alma önerisi ve işe alım AI özellikleri için Gemini anahtarı gerekir; kurulum ve demo senaryoları [S09 asistan belgesindedir](docs/S09-ASSISTANT.md). Site çalışırken **Terminal → Run Task… → Demo: ornek is hareketlerini yaz** görevi tahmin ve anomali ekranları için sentetik geçmiş oluşturur.

## VS Code görevleri

| Görev | İşlev |
|---|---|
| Yerel: ilk kurulum | Servis, ayar, migration ve açık sentetik seed |
| Backend: dogrula | Derleme ve veritabanından bağımsız testler |
| Backend: PostgreSQL entegrasyon testleri | Ayrı geçici veritabanlarında gerçek işlem/erişim/çakışma testleri |
| Backend: yerel Auth dogrula | F5 ile çalışan gerçek API'de dokuz sentetik rolün Supabase girişi |
| Veritabani: tutarliligi kontrol et | Stok, muhasebe, ödeme ve enerji bütünlüğü |
| Veritabani: yerel yedek al | Özel yerel PostgreSQL yedeği |
| Veritabani: yedegi ayri veritabaninda dogrula | Çalışma verisine dokunmadan ayrı geri yükleme kontrolü |
| Yerel: Supabase durdur | Verileri koruyarak yardımcı servisleri durdurma |

API'yi VS Code'daki kırmızı debug karesiyle durdur. Docker arka planda çalışır; bulut yayını veya bulut Supabase hesabı gerekmez. İlk paket/imaj indirmelerinde internet gerekir.

Yerel anahtarlar ve yönetim bağlantısı Git dışındadır. API, `erp_runtime` hesabını kullanır. Migration ve seed normal F5 açılışında uygulanmaz. Ayrıntılar: [yerel veritabanı](docs/LOCAL-DATABASE.md). Cem'e sunulan sınır: [S09 entegrasyonu](docs/AI-INTEGRATION.md).

## Arda - Frontend

`frontend/` klasörü Arda'nın sorumluluğundaki web istemcisidir. React 19, TypeScript, Vite ve Tailwind CSS 4 kullanır.

### Çalışma modları

- **Site: veritabanıyla başlat** görevi canlı veri modunu seçer. Tarayıcıya yerel Supabase adresi ve yayımlanabilir anahtar verilir. ERP işlemleri `/api/v1` üzerinden .NET’e gider.
- **Frontend: demo (bellekte)** görevi Arda’nın bağımsız ekran demosunu açar. Bu modda sayfayı yenilemek örnek veriyi başlangıç durumuna döndürür.
- **Frontend: build** TypeScript ve Vite derlemesini çalıştırır.

### Kod düzeni

- `frontend/src/pages`: giriş ve demo ekranları.
- `frontend/src/live`: gerçek ERP oturumu, sorgular ve işlem formları.
- `frontend/src/components`: uygulama yerleşimi ve ortak arayüz bileşenleri.
- `frontend/src/data`: roller, izinler, sentetik veri ve demo veri deposu.
- `frontend/src/hooks/use-auth.tsx`: demo ve canlı oturum yönetimi.
- `frontend/src/lib`: API istemcisi, Supabase bağlantısı, menü ve yardımcılar.

# Graduation Design Project - Yusuf Backend

Yusuf'un S02–S08 ve S10 backend/veritabanı çalışma alanı. ASP.NET Core, EF Core/Npgsql ve yerel Supabase kullanılır. Proje yalnızca VS Code'dan çalıştırılır. Arda'nın frontend'i ve Cem'in S09/AI uygulaması bu çalışmanın dışındadır.

Depo: [Karabiyik3/graduation-desing-project](https://github.com/Karabiyik3/graduation-desing-project). Gerçek doğrulama sonuçları ve kalan bağımlılıklar: [çalışma durumu](docs/PROGRESS.md).

## İlk kurulum

1. VS Code'da **File > Open Workspace from File** ile `YusufErp.code-workspace` dosyasını aç.
2. Docker Desktop açık olmalı. Mac'te **Settings > Resources > Network > Port binding behavior** ayarı **Localhost by default** olmalıdır. Başlatma görevi dış ağa açık bağlantı görürse servisleri veri silmeden durdurur.
3. **Terminal > Run Task… > Yerel: ilk kurulum** seç. Yerel Supabase, özel ayarlar, ERP migration'ı ve sentetik demo hesapları hazırlanır. Mevcut iş verisi resetlenmez.
4. **Run and Debug > Yusuf ERP - Backend** seçip **F5**'e bas. Yerel servis, derleme ve başlangıç/güvenlik testlerinden sonra Swagger açılır.

Yeni bir bilgisayarda .NET 10 SDK, C# Dev Kit, Docker Desktop ve Python 3 gerekir. macOS için **Yerel: Docker Desktop kur** görevi resmî uygulamayı hazırlar; ilk açılış ve lisans ekranını kullanıcı tamamlar.

## Swagger ile deneme

Adres: **http://127.0.0.1:5080/swagger**.

1. `.local/demo-accounts.json` içinden deneyeceğin rolün sentetik hesabını bul. Bu özel dosya Git'e eklenmez.
2. **Identity > POST /api/development/token > Try it out** ile `email` ve `password` gönder.
3. Dönen `accessToken` değerini üstteki **Authorize** alanına yapıştır.
4. **GET /api/v1/me** ile rolünü kontrol et; sonra ilgili işleme **Try it out > Execute** ile istek gönder.

Her yeni yazma işleminde yeni `requestId` UUID'si kullan. Ağ hatası nedeniyle aynı isteği tekrar gönderirken kimliği koru. Düzenlemelerde son `version` değerini `expectedVersion` olarak gönder. Swagger ve yerel giriş yardımcısı yalnızca Development ortamında açıktır. Ayrıntılı akışlar: [backend kullanımı](docs/BACKEND-WORKFLOWS.md).

`/health/live` API sürecini, `/health/ready` şemayı, sınırlı uygulama hesabını ve yerel Auth erişimini kontrol eder. Eksik bağımlılıkta readiness `503` döner. 18 Kasım’da 68 backend testi geçti. Yerel web istemcisinin API bağlantısı Manager ve Accountant hesaplarıyla doğrulandı.

Normal ERP işlemleri hazırdır. Cem'in S09 öneri/onay sözleşmesini bekleyen iki AI yazması kapalıdır; ayrıntılar çalışma durumu belgesindedir.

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

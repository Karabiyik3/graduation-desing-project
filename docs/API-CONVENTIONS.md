# Backend API sözleşmeleri - B00

## Modül ve bağımlılık sınırı

Tek host `YusufErp.Api` HTTP/DI bileşimini yapar. `YusufErp.Contracts` yalnızca ortak DTO'lar içerir; ASP.NET Core, EF Core veya modül uygulamalarına bağımlı değildir. İş servisleri kendi modülünde geliştirilir. Modüller başka modülün somut controller/DbContext sınıfını kullanmaz; kararlaştırılmış ortak arayüzleri kullanır. Transaction sahibi uygulama koordinatörüdür; alt servisler bağımsız commit yapmaz. B00'da transaction veya iş servisi henüz yoktur.

Kapsam: S02 IdentityAccess, S03 Commerce, S04 Inventory, S05 Finance, S06 Production, S07 HumanResources, S08 Sustainability, S10 Platform. S01 ve S09 için uygulama veya geçici servis üretilmez.

## HTTP ve hata yanıtları

JSON alanları camelCase'tir. İstek/yanıt DTO'ları ORM entity'lerinden ayrıdır. Hatalar `application/problem+json` içerik türünü ve HTTP durumunu kullanır. Her hata güvenli bir `title`/`detail`, kararlı `code` ve `correlationId` içerir. İş alanı doğrulaması eklendiğinde izin verilen alan hataları `errors` sözlüğü olarak döner; B00 henüz iş alanı doğrulaması uygulamaz.

Her istek `X-Correlation-ID` yanıt başlığını alır. İstemciden tek bir geçerli UUID (`D` biçimi) gelirse standart biçime çevrilip korunur; diğer değerler sunucunun ürettiği UUID ile değiştirilir. Bu değer kimlik/yetki veya idempotency anahtarı değildir. Hata gövdesi ve yanıt başlığı aynı correlation ID'yi taşır. Beklenmeyen hata yanıtları exception mesajı/stack trace içermez; uygulamanın hata kaydı yalnızca hata türü ve correlation ID içerir.

| HTTP | Ortak kod | Kullanım |
|---|---|---|
| 400 | invalid_request | Bozuk HTTP/JSON veya bağlama biçimi |
| 401 | authentication_required | Geçersiz/eksik kimlik; B02'de uygulanacak |
| 403 | permission_denied | İzin reddi; B02'de uygulanacak |
| 404 | not_found | Yol veya açıklanmasına izin verilmeyen kayıt |
| 405 | method_not_allowed | Desteklenmeyen HTTP metodu |
| 409 | conflict | Sürüm, durum veya idempotency çatışması; B03 ve modüllerde |
| 422 | validation_failed | İş kuralı/alan doğrulaması; modüllerde |
| 503 | dependency_unavailable | Kullanılamayan bağımlılık |
| 500 | unexpected_error | Güvenli beklenmeyen hata |

`/health/ready`, B00'ın özel `erp_not_initialized` kodunu kullanır. Bu hazır olma kontrolü bugün sabit 503'tür; gerçek veritabanı/schema/Auth denetimi eklenince değiştirilecektir. `/health/live` yalnızca çalışan süreci gösterir. Gerçek ERP rotaları henüz tanımlı değildir. OpenAPI yalnızca Development ortamında sunulur.

## Listeleme ve filtreler

Ortak `PageRequest`: sayfa 1'den başlar, varsayılan sayfa büyüklüğü 20 ve üst sınır 100'dür. Geçersiz değerler sessizce düzeltilmez; hata döner. Offset taşmasına yol açan sayfa reddedilir. Servisler `Validate()` sonucunu HTTP doğrulama yanıtına çevirmeden sorgu çalıştırmaz.

`PageResult<T>`: `items`, `page`, `pageSize`, `totalCount`, `queriedAtUtc`. Filtre alanları ve sıralama seçenekleri her modülün tipli DTO'sunda açıkça izin verilen alanlarla tanımlanır. İstemcinin SQL, tablo/kolon/metot adı çalıştırma yolu yoktur. Her sorgu kararlı bir sıralama ve kimlik üzerinden eşitlik bozucu kullanır. B00'da veritabanı liste sorgusu bulunmaz.

## Sayı, zaman ve komut ilkeleri

- Para `decimal`: iki basamak; miktar/ara maliyet tasarıma göre dört basamak. Yuvarlama ve demo parametreleri ilgili iş servisinde açıkça tanımlanır.
- Olay zamanı UTC `DateTimeOffset` ve veritabanında timezone-aware timestamp'tir. UTC olmayan API girdileri UTC'ye çevrilir; timezone içermeyen olay zamanı kabul edilmez. Takvim günü `DateOnly`/SQL `date` olur.
- Tarih aralığı filtreleri iş günü için başlangıç/bitiş dahil; olay zamanı için başlangıç dahil, bitiş hariç olacak şekilde modül sözleşmesinde adlandırılır. Başlangıcın bitişten sonra olduğu aralık reddedilir.
- Düzenleme komutları `expectedVersion`, kritik komutlar `requestId` taşıyacaktır. B03'e kadar bunların doğrulandığı iddia edilmez. Actor istemci/model beyanından alınmaz.
- Her başarı DTO'su yalnızca gerçekten tamamlanan işlemi ifade eder; boş modüller için sahte örnek başarı eklenmez.

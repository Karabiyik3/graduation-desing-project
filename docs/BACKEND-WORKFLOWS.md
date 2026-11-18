# Backend kullanımı ve demo kuralları

Bütün iş uçları `/api/v1` altındadır. İstekler doğrulanmış Supabase kullanıcı token'ı ve güncel ERP rol eşleştirmesi gerektirir. Entity nesneleri dışarı verilmez; yanıtlar açık DTO/projeksiyonlardan oluşur.

## Swagger

1. Yerel kurulumdan sonra VS Code'da F5 ile API'yi başlat.
2. `http://127.0.0.1:5080/swagger` adresini aç.
3. Git dışındaki `.local/demo-accounts.json` içinden deneyeceğin rolün sentetik giriş bilgilerini bul. Bu dosyayı paylaşma veya Git'e ekleme.
4. `POST /api/development/token` üzerinde **Try it out** ile `email` ve `password` gönder. Bu uç yalnızca Development ve loopback erişiminde yerel Supabase'e giriş isteğini iletir; kendi parola deposunu oluşturmaz.
5. Dönen `accessToken` değerini Swagger'ın **Authorize** alanına yapıştır. Sadece token'ı kullan; arayüz Bearer önekini ekler. Oturum kapandığında veya token süresi dolduğunda yeniden giriş yap. Swagger token'ı kalıcı saklayacak şekilde ayarlanmadı.
6. `GET /api/v1/me` ile güncel rol ve izinleri gör. Başka rolü denemek için **Authorize > Logout** yapıp o sentetik hesapla giriş yap.

Yazma isteklerinin biçimi:

```json
{
  "requestId": "f958c13a-074e-4902-a265-1c0ec536fb03",
  "data": {}
}
```

`data`, Swagger'da ilgili işlemin gösterdiği tipli alanları içerir. Her yeni işleme yeni UUID ver. Ağ/yanıt hatasından sonra aynı isteği aynı UUID ile tekrar gönder. Aynı actor/işlem/UUID ve aynı içerik, kaydedilen ilk sonucu döndürür; aynı UUID ile farklı içerik veya hedef `409` olur. Bu ilk işlem sonucudur; kaydın güncel durumunu GET uçlarından tekrar sorgula. Güncel yetki tekrar kontrol edilir.

Düzenleme ve karar isteklerinde son yanıttaki `version` değerini `expectedVersion` olarak kullan. Kaynak değişmişse `409` sonrası tekrar oku. Sipariş satır kimlikleri sipariş detayından, depo/ürün/hesap kimlikleri ilgili GET listelerinden alınır. Listeler `page` ve en fazla 100 olan `pageSize` kullanır. Tanımsız JSON alanları reddedilir.

## Roller

| Rol | Ana yetki |
|---|---|
| Administrator | Kullanıcı/rol ve ürün/depo tanımları, audit |
| Manager | Satın alma kararı, taslak, özetler ve enerji okuma |
| Sales Officer | Müşteri, satış siparişi, teslimat |
| Purchasing Officer | Tedarikçi, satın alma taslağı ve gönderme |
| Warehouse Officer | Ürün/depo, stok, teslimat/mal kabulü, depo/nakliye enerjisi |
| Accountant | Fatura, ödeme, muhasebe ve ayrıntılı finans raporu |
| Production Planner | Reçete, üretim ve parti enerjisi |
| HR Officer | Personel, izin kararı, mesai ve örnek bordro |
| Employee | Kendi izin talebi ve izin bağlamı |

Operasyonel rol, kendiliğinden Employee veya tüm finans/İK yetkisi vermez. Demo kurulumunda operasyonel hesaplara **ayrıca** Employee rolü atanır. Administrator bütün iş modüllerine otomatik erişmez. Manager ayrıntılı İK ve finans raporlarına erişmez.

## İş akışları

- Satın alma: tedarikçi → Purchase siparişi/Draft → submit → Manager decision → Warehouse receipt → Accountant invoice → payment. Onaysız mal kabulü ve kalan miktarı aşan işlem reddedilir.
- Satış: müşteri → Sales/Confirmed sipariş → delivery → invoice → payment. Sipariş oluşturmak stok tüketmez. Fatura kaynağı teslim edilmiş miktarla sınırlıdır.
- Stok: In, Out veya Transfer. Transferde iki depo gerekir. Ağırlıklı ortalama maliyet, hareketin son miktarında kalan kuruşu korur. Manuel stok hareketi ve kendi muhasebe kaydı bağlantılı ters işlemle düzeltilebilir.
- Muhasebe: manuel fiş dengeli olmalıdır. Manuel fişin ters kaydı eklenebilir. Sipariş/üretim gibi kaynakların otomatik fişi tek başına ters çevrilemez; ilgili kaynağın birlikte düzeltilmesi gerekir. Kaynak iptal/iadeleri için yeni bir iş akışı eklenmedi.
- Üretim: yeni reçete sürümü → plan → gerçek tüketim ve kabul/fire ile completion. Plan stok tüketmez. Bu demo tamamlamasında kabul edilen miktar pozitiftir; kabul + fire = planlanan miktar. Malzeme, işçilik ve genel gider toplamı kabul edilen çıktı maliyetidir.
- İK: kendi izin talebi → HR kararı. Günler Pazartesi–Cuma sayılır; resmî tatil takvimi ve mevzuat hesabı içermez. Bir talep aynı takvim yılı içinde kalır. Bekleyen talep hakkı azaltmaz; onay sırasında hak/çakışma yeniden denetlenir.
- Örnek bordro: dönem `yyyy-MM`; her hafta içi için incelenmiş normal mesai veya onaylı izin gerekir. Fazla mesai = saat × örnek oran. Brüt = örnek temel ücret + mesai; net = brüt − örnek kesintiler. Önceki revizyonun girdi özeti korunur. Resmî bordro/ödeme yapılmaz.
- Enerji: Electricity/kWh ve Fuel/L ayrı tutulur. Measured, Estimated ve Unknown açıkça belirtilir. Unknown miktarı null olur; kapsam için sıfır sayısal dağıtım gönderilebilir, bu yalnızca kapsam bilgisini korur. Bilinen dağıtımlar kaynak toplamını aşamaz.
- Ölçülen enerji, aynı dönem/birim/kapsamın tahminini veya Unknown kaydını `supersedesId` ile değiştirebilir; eski kaynak aktif toplamdan çıkar. Okuma farkı ve mesafe × L/100 km hesapları sunucudadır. Birlikte kullanılan kayıtlar iki kez toplanmaz.
- Nakliye: bir yolculuğun payları en fazla 1 eder. Gönderi kimlikleri gerçek teslimat, mal kabulü veya depo transferine bağlanır. Birim başına rapor için gönderinin kaydedilmiş miktarı ve uyumlu birimi gerekir.

Enerji raporu tamamen seçilen UTC aralığına giren kaynakları kapsar; dönem sınırını kesen kayda otomatik oranlama yapılmaz. Kaynak toplamı veya seçilen dağıtım kullanılır. kWh ve litre, pozitif ve belgeli bir dönüşüm faktörü açıkça seçilmeden birleştirilmez. Veri/faktör/payda eksikse sonuç null ve gerekçeli döner; hiç kayıt olmayan sorgu boş listedir. Kaynak/karşılaştırma verisi tasarruf veya nedensellik iddiası değildir.

## İşlem ve kayıt kuralları

Ticari süreçler, stok ve finans aynı scoped context ve transaction'ı kullanır. Alt servislerin `SaveChanges` çağrısı commit değildir. Kritik bakiye ve kaynak kayıtları kilitlenir; olmayan stok satırları sıralı transaction advisory kilitleriyle korunur. PostgreSQL Serializable izolasyonu çakışan isteklerden birini `409` ile reddedebilir; aynı requestId ile yeniden dene.

Başarı audit'i ve önceki istek sonucu iş kayıtlarıyla birlikte commit edilir. Reddetme/hata audit'i ayrı işlemde, veritabanı erişilebiliyorsa yazılır. Token, parola, tam istek içeriği ve gereksiz personel verisi audit'e yazılmaz. Hareket/muhasebe geçmişi SQL izinleri, trigger ve uygulama denetimiyle doğrudan düzenleme/silmeye kapalıdır.

Gerçekleştirilen doğrulamalar ve bekleyen entegrasyonlar `docs/PROGRESS.md` içindedir. S09 sınırı `docs/AI-INTEGRATION.md` içindedir.

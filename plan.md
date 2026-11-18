# ERP Bitirme Projesi — Ortak Akış ve Yusuf Backend Planı

## Amaç ve kaynaklar

Bu plan, Mockups PDF’deki ekran akışlarını ve `graduation-desing-project/AGENTS.md` içindeki sorumluluk sınırlarını birlikte izler. Mockup, tıklanabilir statik prototip ve sentetik örnek veridir; gerçek uygulama veya API davranışının tamamlandığını göstermez.

Bu belgede frontend ekranları ürün akışını ve Yusuf’un backend gereksinimlerini tarif eder. Frontend’in uygulanması Arda’nın kapsamıdır; Yusuf’un işi yalnızca backend/veritabanı, ortak sözleşmeler ve açıkça belirtilen entegrasyon sınırıdır. S09 Knowledge and AI uygulaması Cem’in kapsamıdır.

## Sabit teknik ve ürün kararları

- Yerel geliştirme, VS Code, Docker ve yerel Supabase; buluta yayınlama yok.
- Backend: ASP.NET Core/.NET, EF Core, Npgsql ve Supabase PostgreSQL.
- Tek .NET host içinde modüler monolit; ERP verisine erişim backend üzerinden.
- Sektöre özel kapsam yok; tek şirket, birden fazla depo.
- Finansal/ticari kayıtlar için transaction, sürüm/idempotency ve audit kuralları uygulanır.
- Gizli bilgiler koda, Git’e, seed verisine veya loglara yazılmaz.
- Takvim/teslim tarihi, performans hedefi veya AI başarı ölçütü varsayılmaz.

## Mockup akışları ve sahiplik

| Mockup ekranları | Akış | Frontend sahibi | Yusuf’un backend kapsamı |
|---|---|---|---|
| UI01–UI05 | Giriş, panel, kullanıcı/izin, ürün/depo, iş ortakları | Arda | S02 kimlik/izin; S10 panel; S03/S04 sorgu servisleri |
| UI06–UI10, UI34, UI36 | Satış, satın alma, karar, teslimat/mal kabul, stok sonucu | Arda | S03 ticari servisler; S04 stok ve değerleme |
| UI11–UI14, UI37, UI40–UI42 | Fatura, ödeme, defter, düzeltme/ters kayıt | Arda | S05 finans ve muhasebe servisleri |
| UI15–UI18, UI33, UI35 | BOM, üretim ihtiyacı/tamamlanması, fire ve stok etkisi | Arda | S06 üretim; S04/S05 ile transaction |
| UI19–UI21, UI39 | Çalışan, izin, mesai, örnek bordro taslağı | Arda | S07 İK; hassas alan yetkisi; yalnızca demo bordro |
| UI22–UI32, UI38 | Belge ve AI yanıt/sorgu/öneri/sonuç/hata akışları | Arda + Cem (S09) | Yusuf yalnızca S10’daki kontrollü ERP araç adaptörleri ve ortak güven sözleşmesi |
| Mockup’ta yok | Enerji/nakliye ve göstergeler | Ekran kapsamı ayrıca belirlenir | S08 backend Yusuf’un kapsamındadır; B08’de geliştirilir |

Yusuf’un AI bağlantısı yalnızca kontrollü `IErpTools` adaptörlerini ve belirlenmiş iki AI yazma eyleminin normal ERP servislerine güvenli delege edilmesini kapsar: `CreatePurchaseDraft` ve `RequestOwnLeave`. RAG, belge indeksleme, embedding/vektör arama, prompt, sohbet koordinasyonu, model sağlayıcısı ve S09 tabloları Cem’in kapsamındadır.

## Sıralama

Mockup’a göre kullanıcı deneyimi ilk olarak ortak kabuk ve UI01–UI14 akışlarıyla görünür hale gelir. Bu frontend işi Arda’ya aittir; Yusuf bu sırada ilgili API sözleşmelerini ve backend temelini aşağıdaki B01–B10 sırasıyla geliştirir. UI’lar mockup/sentetik veri ile prototiplenebilir, fakat gerçek API entegrasyonu tamamlanana kadar gerçek veriyle çalıştıkları iddia edilmez.

### Başlangıç — B00 (AGENTS.md’de tamamlandı olarak kayıtlı)

- [x] Backend iskeleti, modül sınırları ve bağımlılık yönleri
- [x] Yapılandırma doğrulaması, merkezi hata cevabı, correlation ID, OpenAPI/DTO ilkeleri
- [x] Listeleme, filtre/sayfalama, tarih-saat kuralları ve yerel çalıştırma belgesi
- [x] AGENTS.md’de belirtilen doğrulama: derleme, 16/16 test ve VS Code F5 başlatması

Not: Bu durum, AGENTS.md’deki 3 Kasım 2026 ilerleme kaydına dayanır; bu belge güncellenirken doğrulama yeniden çalıştırılmadı.

### B01–B03 — Veritabanı, kimlik ve ortak komut altyapısı

- [ ] **B01** Özel ERP şeması, EF Core modelleri/migration, temel tablolar, kısıtlar, seed ve sınırlı runtime DB hesabı
- [ ] **B02** Supabase JWT doğrulaması ve güncel `app_users`/rol/izin üzerinden actor çözümlemesi
- [ ] **B03** Unit of work/transaction sınırı, `command_requests`, sürüm/idempotency, kilit sırası ve `audit_events`

### B04–B05 — Ticaret, stok ve finans: UI01–UI14’ün backend temeli

- [ ] **B04** Ürün/depo, stok hareketi/defteri, bakiye, değerleme, kullanılabilirlik ve stok kuralları
- [ ] **B05** İş ortakları, satış/satın alma siparişi, karar, teslimat, mal kabul, fatura, ödeme dağıtımı, dengeli muhasebe ve raporlar
- [ ] Bu akışları besleyecek liste/detay sorguları ve S10 dashboard özetleri

### B06–B08 — Üretim, İK ve sürdürülebilirlik

- [ ] **B06** Tek seviyeli BOM, üretim emri/ihtiyaç, tüketim, fire, tamamlama ve maliyet
- [ ] **B07** Çalışan, kendi izin talebi, HR karar akışı, çalışma/mesai ve demo bordro taslağı
- [ ] **B08** Enerji/nakliye girdileri, kaynak ve birim korunumu, dağıtımlar ve göstergeler

### B09–B10 — S10 kontrollü adaptörler ve entegrasyon

- [ ] **B09** Yetkili dashboard/audit sorguları ve tipli `IErpTools` adaptörleri; yalnızca allowlist’li ERP işlemleri
- [ ] **B09** S09 entegrasyon sınırında güncel actor, yetki, sahiplik, kayıt sürümü ve onay doğrulamasını koru; AI uygulamasını üstlenme
- [ ] **B10** Modüller arası iş akışlarını, transaction/idempotency/yetki kurallarını ve yerel kurulum belgelerini doğrula

## MVP kabul ölçütleri

- [ ] UI01–UI14 akışlarına backend sözleşmeleri ve gerçek ERP API’leri sağlanır.
- [ ] Supabase kimliği ile ERP rol/yetkisi ayrıdır; API her istekte güncel yetkiyi doğrular.
- [ ] Teslimat, mal kabul ve üretim tamamlama ilgili stok/finans/sonuç/audit etkilerini tek transaction’da yazar.
- [ ] Kritik komutta aynı `requestId` tekrar iş etkisi yaratmaz; aynı kimliğin farklı içeriği çakışma verir.
- [ ] Ödeme dağıtımı ve muhasebe fişleri bakiye/borç-alacak kurallarını korur; geçmiş kayıtlar ters kayıtla düzeltilir.
- [ ] İK hassas alanları korunur; bordro yalnızca örnek taslaktır.
- [ ] S08 göstergeleri kaynak/birim ve Measured/Estimated/Unknown durumunu korur; eksik veri sıfır sayılmaz.
- [ ] AI modülü hazır olduğunda Yusuf’un araç adaptörleri yalnızca belirlenmiş sözleşme ve iki yazma eylemi üzerinden bağlanır.

## İzleme

Backend işleri ve doğrulama adımları `todo.md`’de tutulur. Görevler yalnızca uygulanıp ilgili doğrulama gerçekten yapıldıktan sonra tamamlandı işaretlenir. Bir test/bağımlılık çalıştırılamadıysa başarılı kabul edilmez; sebebi ve kalan entegrasyon işi not edilir.

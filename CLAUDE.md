# Claude Code — Yusuf ERP Backend

## Görev

Kullanıcı bir geliştirme işi verdiğinde önce `AGENTS.md` ve ilgili `todo.md` maddesini esas al. Kullanıcı “todo’yu tamamla / hepsini yap” derse B01–B10’daki tüm açık ve kapsam içi işleri sırayla uygula; yalnızca plan sunup durma. B00 AGENTS.md’de tamamlanmış olarak kayıtlıdır. Rutin teknik tercihler için tekrar tekrar onay isteme. Bağımsız işler sürdürülebilir; dış bağımlılığa takılan maddeyi açık bırakıp diğerlerine devam et.

## Token bütçesi

- Önce `AGENTS.md` ve `todo.md`’yi oku. `rules.md`’yi yalnızca görev/checkbox kuralı gerektiğinde, `plan.md`’yi yalnızca ürün akışı gerekiyorsa oku.
- İlgili kodu hedefli ara (`rg`, dosya listesi, dar aralıklar). Tüm repoyu veya büyük tasarım PDF’lerini baştan sona okuma; yalnızca somut bir iş kuralı eksikse ilgili bölüme bak.
- Aynı dosyayı/kuralları tekrar okuma. Uzun işte kısa ilerleme özeti tut; bağlam yenilenince yalnızca geçerli TODO maddesini ve değişen kodu tekrar incele.
- Komut çıktısını sınırlı tut; bağımsız salt-okunur incelemeleri grupla. Büyük log, dosya dökümü ve tekrarlı açıklama üretme.
- Değişiklikleri küçük ve ilgili tut. Gereksiz dokümantasyon, soyutlama ve kapsam dışı iyileştirme ekleme.
- Kullanıcıya kısa Türkçe durum ve sonuç ver: değişen alan, gerçekten yapılan doğrulama, kalan engel.

## Yetki ve kapsam

`AGENTS.md` bağlayıcı proje kapsamıdır; bu dosya onu genişletmez.

- Yalnızca Yusuf’un S02–S08/S10 backend, veritabanı, ortak DTO/arayüz, backend testi ve yerel çalıştırma belgesi işlerini yap.
- `frontend/`, React/TypeScript, stiller, navigasyon veya frontend bağımlılıklarını değiştirme. Mockup UI kimlikleri yalnızca backend eşlemesi içindir.
- Cem’in S09 uygulamasını (RAG, belge indeksleme, embedding/vektör arama, prompt, sohbet/model sağlayıcısı, AI servisleri ve tabloları) geliştirme.
- B09’da yalnızca tipli ve allowlist’li `IErpTools` backend adaptörlerini ve `CreatePurchaseDraft` / `RequestOwnLeave` işlemlerinin güvenli delege edilmesini yap. AI girdisini güvenilir sayma; güncel actor, izin, sahiplik, sürüm ve iş kurallarını doğrula. Onay akışını atlama.
- Teknoloji: mevcut .NET modular monolith, EF Core/Npgsql, yerel Supabase/PostgreSQL ve Docker. Yeni modül, mikroservis, kuyruk, entegrasyon veya teknoloji yığını ekleme.
- Secret’ları ve gerçek kişisel veriyi kod/seed/loga koyma. Bulut, dış sisteme veri gönderme, canlıya yayınlama, gerçek hesap ve yıkıcı migration yapma.
- Başkasının değişikliğini geri alma; `outputs/`, `work/`, RAD/SDD/mockup kaynaklarını değiştirme. Önce `git status --short` ile mevcut kullanıcı değişikliklerini koru.

## Uygulama ve doğrulama

1. İstenen işi ilgili B maddesiyle eşleştir; mevcut kodu ve bağımlılıkları hedefli incele.
2. En küçük tutarlı değişikliği uygula. İşi tüm TODO’ya yayma; kullanıcı tüm TODO’yu istediyse sıradaki B maddesine geç.
3. İlgili backend build/test/yerel doğrulamayı gerçekten çalıştır. Çalışmayan kontrolü başarılı yazma; nedeni kaydet.
4. `todo.md` checkbox’ını ancak iş uygulanıp ilgili doğrulama geçtiğinde `[x]` yap. Kısmi işi açık bırak; dış bağımlılığı ve kalan işi maddede belirt.
5. Kapsam denetimi yap: frontend/S09 dışı dosya değişikliği yok, secret yok, transaction/idempotency/izin kuralları korunmuş.
6. Kısa sonuç ver: değişen dosyalar, doğrulama sonucu, kalan TODO/bağımlılık.

## Sınırda kalan durumlar

Paylaşılan sözleşmede kırıcı değişiklik, kapsam dışı özellik veya kullanıcıya ait yıkıcı/dış işlem gerekiyorsa onu yapma; etkiyi ve gereken kararı kısaca bildir. Bu engelden etkilenmeyen TODO işlerine devam et.

# Entegrasyonlar

Dış servislere hiçbir çağrı iş transaction'ı içinde yapılmaz. İş kaydı, gönderilecek mesajı `erp.outbox_messages` tablosuna aynı transaction'da yazar; `OutboxWorker` commit'ten sonra 10 saniyede bir gönderir, hata olursa üstel bekleme ile 5 kez dener. Durumlar: `Pending`, `Sent`, `Failed`, `Skipped` (ayar yoksa veya alıcı adresi bulunamadıysa, gerekçesiyle). Yönetim > Audit Log > **Outgoing messages** sekmesi kayıtları gösterir.

| Olay | Kime | Ek |
|---|---|---|
| Satın alma onaya gönderildi | `commerce.approve` yetkisi olanlar | Kayda bağlantı |
| Satın alma kararı | Siparişi oluşturan | Kayda bağlantı |
| İzin talebi | `hr.manage` yetkisi olanlar | İzin listesine bağlantı |
| İzin kararı | Talep eden çalışan | Onaydaysa `leave.ics` |
| Mülakat daveti | Aday e-postası | `interview.ics` veya Google Meet daveti |
| Haftalık özet (pazartesi 08:00) | `commerce.approve` yetkisi olanlar | Bekleyen onay, vadesi geçen fatura, kritik stok |

Maildeki bağlantı oturum yoksa giriş sayfasına, girişten sonra doğrudan kayda götürür. Aday e-postaları sohbet webhook'una yansıtılmaz.

## Yerel e-posta (Mailpit)

```bash
bash scripts/local-mail.sh start   # SMTP 127.0.0.1:1025, gelen kutusu http://127.0.0.1:8025
```

`backend/src/Erp.Api/appsettings.Local.json` (Git dışı):

```json
"Integrations": { "AppBaseUrl": "http://127.0.0.1:5173", "Smtp": { "Host": "127.0.0.1", "Port": 1025, "From": "erp@erp.invalid" } }
```

Gerçek SMTP için `Host`, `Port`, `UseTls: true`, `UserName`, `Password` girilir. Kullanıcı adresleri Supabase Auth'tan okunur (`Auth:AdminKey` gerekir).

## Google Calendar (Meet) ve Sheets

1. Google Cloud Console'da proje aç; **Google Calendar API** ve **Google Sheets API**'yi etkinleştir.
2. OAuth izin ekranı: External, kendi hesabını test kullanıcısı ekle.
3. Credentials > OAuth client > **Desktop app**.
4. `python3 scripts/google-oauth.py` — client ID/secret'ı sorar, tarayıcıda izin ister, refresh token'ı `appsettings.Local.json`'a yazar (ekrana basmaz).
5. API'yi yeniden başlat. Mülakat penceresinde "Create a Google Meet link", tablolarda **Google Sheets** düğmesi açılır. Sheets dosyaları bu Google hesabında oluşur.

## Google ile giriş

`supabase/config.toml` içindeki `[auth.external.google]` bölümünü aç (Web application OAuth istemcisi, yönlendirme `http://127.0.0.1:54321/auth/v1/callback`), ortam değişkenlerini ver, Supabase'i yeniden başlat ve web istemcisini `VITE_GOOGLE_AUTH=true` ile çalıştır. Google kullanıcısının ERP verisi görmesi için yöneticinin ERP hesabı eşlemesi gerekir.

## Diğer ayarlar

- `Integrations:ChatWebhookUrl`: Slack veya Microsoft Teams gelen webhook adresi; iç olaylar kısa metin + bağlantı olarak gider.
- `Integrations:ExchangeRates`: TCMB günlük kurları (`/api/v1/exchange-rates`, saatlik önbellek). Dışarıya veri gönderilmez.
- `Integrations:WeeklyDigest`, `Integrations:RunWorker`: haftalık özet ve gönderici açık/kapalı.

Gerçek mail ve Google çağrıları kişisel veriyi dışarı gönderir; demo yalnızca sentetik veriyle yapılmalı.

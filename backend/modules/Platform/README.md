# S10 - Platform

Ortak transaction, audit, idempotency, dashboard ve tipli backend adaptörleri. S09 onaylı yazma entegrasyonu henüz kapalıdır.

Uygulama dosyaları tek host içinde `backend/src/YusufErp.Api/` altındadır: Platform/CommandExecutor.cs, Platform/AuditOutcomeMiddleware.cs, Platform/ErpTools.cs. Ortak DTO ve arayüzler `YusufErp.Contracts/Erp/` içindedir.

Gerçek doğrulamalar ve kalan bağımlılıklar için `docs/PROGRESS.md`; kullanım için `docs/BACKEND-WORKFLOWS.md` okunur. Frontend ve S09 uygulaması bu modülün kapsamı değildir.

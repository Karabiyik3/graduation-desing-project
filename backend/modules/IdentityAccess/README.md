# S02 - IdentityAccess

Token doğrulama, güncel kullanıcı/rol/izin ve yönetilen Auth subject eşleştirmesi.

Uygulama dosyaları tek host içinde `backend/src/YusufErp.Api/` altındadır: Identity/IdentityService.cs, Identity/ActorAccess.cs, Identity/AuthRegistration.cs. Ortak DTO ve arayüzler `YusufErp.Contracts/Erp/` içindedir.

Gerçek doğrulamalar ve kalan bağımlılıklar için `docs/PROGRESS.md`; kullanım için `docs/BACKEND-WORKFLOWS.md` okunur. Frontend ve S09 uygulaması bu modülün kapsamı değildir.

# Aşama 1 — Temizlik ve güvenlik: tasarım

Tarih: 2026-11-25 · Dal: `phase-1-security` · Durum: onay bekliyor

## Amaç ve neden

Scentia gerçek bir ürün olarak App Store, Google Play ve web'de yayına çıkacak. Bugünkü kodda
bir kullanıcının kendine ücretsiz Premium tanımlamasına, başkasının aboneliğini iptal etmesine
ve sahte yorumların gerçekmiş gibi gösterilmesine izin veren açıklar var. Bunlar kapanmadan
hiçbir yeni özellik üzerine inşa edilmemeli. Bu aşama, sonraki aşamaların (gerçek parfüm
kataloğu, öneri motoru, e-posta link girişi) güvenle üstüne kurulacağı zemini hazırlar.

## Hedefler

1. Abonelik, Premium süresi, sayaçlar ve Stripe bilgileri **yalnızca sunucuda** (Cloud Functions,
   Admin SDK) değişebilir. İstemci bunlara yazamaz.
2. Davet kodu ödülü sunucuda, tek seferlik ve kötüye kullanılamaz şekilde verilir.
3. Abonelik iptali yalnızca hesabın kendi aboneliğine uygulanır.
4. Admin paneli yalnızca `admins/{uid}` kaydı olan kişiye açılır.
5. Yapay zekânın uydurduğu yorumlar uygulamadan kaldırılır.
6. Proje derlenir (eksik paket, eski model adı düzeltilir), depo temizlenir.
7. Her güvenlik kuralı otomatik testle kanıtlanır (Firestore emulator).
8. Bu aşamanın dokümanları yazılır: PROJECT_BRIEF, CLAUDE.md, AGENTS.md, DECISIONS,
   SECURITY_MODEL (+AUTH_MODEL), DATA_PRIVACY (ilk taslak).

## Hedef dışı (bu aşamada yapılmayacak)

- Gerçek parfüm kataloğu ve öneri algoritması (Aşama 2–3).
- E-posta link ile giriş ve Facebook girişi (Aşama 4).
- Stripe'tan uygulama içi satın almaya (IAP) geçiş: Premium sorusu yanıtlanınca ayrı karar.
- Firebase App Check: Expo + Firebase JS SDK ile mobilde yerel modül gerektirir, Aşama 4'te
  giriş akışıyla birlikte ele alınacak.

## Anti-hedef

Güvenlik düzeltmesi uygulamadaki mevcut akışları (kayıt, favori, arama, bildirim, admin
abonelik değiştirme) bozarsa aşama başarısız sayılır, kurallar ne kadar sıkı olursa olsun.

## Değerlendirilen yaklaşımlar

| | Yaklaşım | Artı | Eksi |
|---|---|---|---|
| **A (seçilen)** | Kurallarla alan beyaz listesi + hassas yazmaları Cloud Functions'a taşıma | Az değişiklik, kalıcı, mevcut veri yapısı korunur | Kurallar biraz daha uzun |
| B | `users/{uid}` + sadece sunucunun yazdığı `users/{uid}/private/account` ayrımı | En temiz ayrım | Uygulama, admin ve sunucuda tüm okuma yerleri değişir, ~2 kat iş |
| C | Kurallara sadece "abonelik alanı değişemez" eklemek | En hızlı | Davet sistemi istemcide kaldığı için açık kapanmaz |

Atlas A'yı seçti (2026-11-25). Kod yönetimi: GitHub tek doğru kaynak, her aşama ayrı dal + PR.

## Tasarım

### Firestore kuralları (`backend/firestore/firestore.rules`)

- `users/{uid}`
  - **create**: yalnızca sahibi; belge tam olarak `uid, email, displayName, photoURL?, createdAt,
    subscription == 'free', favoritesCount == 0, searchCount == 0` alanlarını içerebilir.
  - **update (sahibi)**: `diff().affectedKeys().hasOnly([...])` ile yalnızca
    `displayName, photoURL, expoPushToken, pushEnabled, pushRegisteredAt, language, preferences`.
  - **update (admin)**: serbest (admin panelinden abonelik değiştirme sürer).
  - `favorites`, `searches` alt koleksiyonları sahibine açık kalır; belge boyutu/alan doğrulaması eklenir.
- `referrals/{uid}`
  - **read**: giriş yapmış herkes (kod sorgusu için) — yalnızca `code, uid, uses, maxUses` alanları var.
  - **create**: sahibi, sabit değerlerle (`uses == 0, maxUses == 50, rewardDays == 30`).
  - **update/delete**: istemciye kapalı; sayaç sunucuda artar.
- `analytics/{id}`: create'te alan ve boyut doğrulaması (spam'e karşı).
- `catalog`, `admins`: bugünkü gibi.

### Sunucu fonksiyonları (`backend/functions/src`)

- **Sayaçlar**: `favoritesCount` ve `searchCount` artık istemciden değil, `onDocumentCreated` /
  `onDocumentDeleted` tetikleyicilerinden artar/azalır (`users/triggers.ts`).
  İstemcideki `increment` çağrıları kaldırılır.
- **`applyReferralCode` (callable, yeni)**: tek transaction içinde
  kodu bulur → kendi kodu değil mi → kullanıcı daha önce davet kodu kullanmamış mı
  (`referredBy` yok) → hesap 7 günden yeni mi → `uses < maxUses` mi → iki tarafa
  `rewardDays` gün Premium ekler, `uses` artırır. İstemcideki `applyReferralCode` bu fonksiyonu çağırır.
- **Stripe**
  - `cancelSubscription`: istemcinin gönderdiği id yerine kullanıcının belgesindeki
    `stripeSubscriptionId` kullanılır.
  - `createSubscription`: `priceId` ortam değişkenindeki üç fiyattan biri değilse reddedilir.
  - `stripeWebhook`: işlenen olay id'leri `stripeEvents/{eventId}` içinde tutulur (tekrar gelen
    olay ikinci kez işlenmez); `customer.subscription.updated` de işlenir.
- **Model**: `findFragrances` güncel modele geçer; yorum (`reviews`) üretimi istem ve şemadan çıkar.
- **Plan limitleri** (Claude'un kararı, değiştirilebilir): free 3/gün · 15/ay, essential
  10/gün · 100/ay, premium 100/gün · sınırsız. Bugünkü "günde 5, ayda 3" çelişkisi giderilir.

### Mobil uygulama (`app/`)

- `Fragrance` tipinden `reviews` çıkar; kart ve detay ekranında "Topluluk yorumları yakında"
  boş durumu gösterilir (Aşama 5'te gerçek yorumlar gelecek).
- `expo-localization` bağımlılığı eklenir.

### Admin paneli (`admin/`)

- `AdminGate` bileşeni: Google ile giriş → `admins/{uid}` okunur → yoksa erişim reddedilir.
  Tüm sayfalar bu bileşenle sarılır.

### Depo temizliği

- `.gitignore`'daki geniş `*secret*` / `*credential*` desenleri yerine belirli dosya adları.
- README: GitHub'daki İngilizce README kalır, Türkçe kurulum `docs/SETUP_TR.md`'de.
- Yerel klasördeki boş `{app,backend,admin}` dizini, yerel klasör git'e bağlanırken silinir.

### Testler

- `backend/` altına `@firebase/rules-unit-testing` + Firestore emulator ile kural testleri:
  kendine Premium yazma, başkasının belgesine yazma, sayaç değiştirme, referral güncelleme
  reddedilmeli; izinli alanlar ve admin yazmaları kabul edilmeli.
- Davet ve iptal fonksiyonları için birim testleri (`firebase-functions-test`).

### Dokümanlar (İngilizce, depo dili İngilizce olduğu için — Claude'un kararı)

`PROJECT_BRIEF.md`, `CLAUDE.md`, `AGENTS.md` kökte; `docs/DECISIONS.md`,
`docs/SECURITY_MODEL.md`, `docs/DATA_PRIVACY.md`.

## Kısıtlar

- Para harcanmaz: Firebase Spark/Blaze ücretsiz kotası içinde, ücretli servis eklenmez.
- Mevcut Firestore verisi taşınmaz; şema değişmez, yalnızca yazma yetkileri değişir.
- Emulator testleri Java gerektirir (Firestore emulator); CI'da ve yerelde çalıştırılabilir olmalı.

## Uygulayıcıya bırakılanlar

Kural fonksiyonlarının adlandırılması, test dosya düzeni, `AdminGate` görünümü, hata
mesajlarının metni.

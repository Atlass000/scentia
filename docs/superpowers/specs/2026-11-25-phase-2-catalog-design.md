# Aşama 2 — Parfüm veritabanı: tasarım

Tarih: 2026-11-25 · Dal: `phase-2-catalog` (`phase-1-security` üzerine) · Durum: onay bekliyor

## Amaç ve neden

Bugün uygulamadaki her parfüm Claude'un tahmini: var olmayan parfüm, yanlış nota gösterebilir
ve her arama para tutar. Bu aşamanın sonunda uygulama **yalnızca gerçek parfümleri** gösterir;
bunlar bizim Firestore kataloğumuzda, kaynağı ve lisansıyla birlikte durur. Katalog,
kullanıcıların gerçekten aradığı parfümlerle ve kullanıcı/admin katkısıyla büyür (ADR-002, yaklaşım A).

## Hedefler

1. `catalog` koleksiyonu: normalize edilmiş parfüm kayıtları, her biri kaynak + lisans bilgisiyle.
2. `notes` sözlüğü: nota adları, eş anlamlıları (örn. "Agarwood" = "Oud"), aile, TR/EN çeviri.
3. Kaynak bağlayıcıları: **Scento** (REST) ve **Perfume Picks** (MCP over HTTP), ortak bir arayüzle.
4. İstek üzerine zenginleştirme: arama kataloğa bakar; yeterli sonuç yoksa kaynaklara sorar,
   gelenleri kaydeder ve döner. Toplu kopyalama yok.
5. Uygulamanın Bulucu ekranı artık `searchFragrances` çağırır: sonuçlar gerçek katalog kayıtları,
   basit ve açıklanabilir bir sıralamayla (seçilen notalarla örtüşme). Aramada Claude kullanılmaz.
6. Kullanıcı "Eksik parfüm öner" formu → `catalogSubmissions` → admin panelinde onay/ret.
7. Haftalık zamanlanmış görev: 30 günden eski kayıtları kaynağından tazeler (yalnızca bizde olanları).
8. Kaynak sözleşme testleri (contract test): GitHub Actions gerçek API'lere bağlanıp yanıt
   biçimini doğrular ve örnek yanıtları kaydeder (bu oturum o sitelere erişemiyor).
9. Dokümanlar: DATABASE_SCHEMA, INTEGRATIONS, GLOSSARY, MIGRATION_STRATEGY.
10. İzin e-postası taslakları (Perfume Picks, ScentVerdict, ScentRev) — Atlas gönderir.

## Hedef dışı

- Gelişmiş öneri algoritması (yoğunluk kaydırıcıları, mevsim, akor vektörleri): Aşama 3.
  Bu aşamada sadece nota örtüşmesi + niş/designer filtresi.
- Kullanıcı puan ve yorumları: Aşama 5.
- Fiyat bilgisi: hiç saklanmayacak (ADR-002).
- ScentVerdict / ScentRev bağlayıcıları: izin ve koşullar netleşince.

## Anti-hedefler

- Bir kaynağın tüm kataloğunu döngüyle çekmek (Scento'nun koşulları "rakip katalog kurmak için
  toptan kopyalamayı" yasaklıyor).
- Kaynaktan gelmeyen bir notayı, yılı ya da açıklamayı uydurmak; eksik alan boş kalır.
- Kaynakları rate limit'lerinin üstünde zorlamak.

## Değerlendirilen yaklaşımlar

| | Yaklaşım | Neden |
|---|---|---|
| **A (seçilen)** | Kendi katalog + istek üzerine önbellek + katkı + izin e-postaları | Yasal, veri bizde, hemen başlar |
| B | Sadece canlı sorgu, saklamadan | Kaynak düşerse uygulama düşer; Aşama 3 algoritması kurulamaz |
| C | İzinleri bekleyip toplu içe aktarma | Haftalarca beklemek, belki hiç |

Atlas A'yı seçti (2026-11-25).

## Kaynak koşulları (2026-11-25 itibarıyla)

- **Scento** (`https://www.scento.com/api/perfume/v1`): ücretsiz, anahtarsız. Koşullar okuyan
  araç yapmaya izin veriyor; aşırı istek ve "rakip katalog için toptan kopyalama" yasak. Her yanıt
  bir scento.com sayfasına bağlanıyor → biz de kaydın yanında bu bağlantıyı gösteririz.
  `/materials/match` en fazla 4 nota alır ve hepsinin bulunmasını ister (VE).
- **Perfume Picks** (MCP: `https://jdkwlwyysgofljkobpmr.supabase.co/functions/v1/mcp`):
  "kaynak göstererek serbestçe alıntılayın"; dakikada 60 çağrı. Ticari kullanım yazılı değil →
  izin e-postası gönderilene kadar yalnızca istek üzerine kullanılır, atıf zorunlu.

## Tasarım

### Veri modeli (ayrıntısı `docs/DATABASE_SCHEMA.md`'de)

`catalog/{id}` — `id` = `house` ve `name`'in normalize slug'ı (`tom-ford--oud-wood`):
`name, house, year?, concentration?, gender?, family?, perfumers[]`,
`notes: { top[], heart[], base[], unknown[] }` (nota kimlikleri), `noteIds[]` (sorgu için düz liste),
`accords[] {name, strength?}`, `description?` (yalnızca kaynağın metni),
`sources[] { source, sourceId, url, attribution, license, fetchedAt }`,
`status: 'published' | 'hidden'`, `createdAt, updatedAt, refreshedAt`, `saveCount`.

`notes/{noteId}` — `name, names {tr, en}, aliases[], family`.
`catalogSubmissions/{id}` — kullanıcı önerisi, `status: pending | approved | rejected`.
`sourceCache/{hash}` — bir kaynağa yapılan sorgunun kısa ömürlü önbelleği (aynı soruyu 7 gün
tekrar sormamak için; içinde yalnızca bulunan katalog id'leri).

Kurallar: `catalog` ve `notes` herkese okunur (Aşama 6'daki web/SEO için de gerekli), yalnızca
sunucu/admin yazar. `catalogSubmissions`: kullanıcı kendi önerisini oluşturur ve okur; admin
yönetir. `sourceCache` sunucuya özel. Hepsi kural testleriyle.

### Sunucu (`backend/functions/src/catalog/`)

- `sources/types.ts` — `SourceAdapter { id; searchByNotes(notes); searchByName(q); get(sourceId) }`
  → `RawFragrance`.
- `sources/scento.ts`, `sources/perfumePicks.ts` — HTTP istemcisi, zaman aşımı, yeniden deneme,
  istek hızı sınırlayıcı, zod ile savunmacı ayrıştırma (beklenmeyen alanlar kaydı bozmaz).
- `normalize.ts` (saf, testli): nota adı → nota kimliği (eş anlamlılar), slug üretimi,
  ev adı birleştirme ("Maison Francis Kurkdjian" = "MFK"), alan temizleme.
- `merge.ts` (saf, testli): aynı parfüm iki kaynaktan gelirse tek kayıt; kaynaklar listesi
  birleşir, alan çakışmasında daha çok bilgi veren kaynak kazanır, hiçbir alan uydurulmaz.
- `rank.ts` (saf, testli): seçilen notalarla örtüşme puanı (tam eşleşme > aile eşleşmesi),
  niş/designer filtresi, kararlı sıralama, eşitlikte popülerlik (`saveCount`).
- `searchFragrances` (callable): girdi doğrulama → plan limiti (mevcut `rateLimit`) →
  katalogda `noteIds array-contains-any` sorgusu → sonuç azsa kaynaklara sor (önbellek kontrolü,
  en fazla 4 notalık gruplar) → `merge` + `upsert` → `rank` → ilk 10.
- `refreshCatalog` (haftalık zamanlanmış): `refreshedAt` 30 günden eski kayıtları kaynağından
  tazeler, dakikada sınırlı sayıda.
- `submitFragrance` yerine istemci doğrudan `catalogSubmissions`'a yazar (kurallarla sınırlı);
  admin onayı `approveSubmission` callable'ı ile kataloğa geçer.
- `findFragrances` (Claude) kaldırılır; Anthropic bağımlılığı ve gizli anahtarı Aşama 3'e kadar
  kullanılmaz (Aşama 3'te açıklama metni için yeniden değerlendirilecek).

### Mobil uygulama

- `Fragrance` tipi katalog kaydına dönüşür (`id`, `sources`, `notes` dizileri).
- Bulucu ekranı notaları `notes` sözlüğünden alır (sabit liste `aiService.ts`'ten çıkar),
  `searchFragrances`'ı çağırır. Yoğunluk/mevsim kaydırıcıları Aşama 3'e kadar görünür kalır ama
  "yakında" olarak işaretlenir — ya da gizlenir (Claude'un kararı: gizlenir, yanıltmamak için).
- Kartta ve detayda "Kaynak: Scento" gibi atıf ve kaynak bağlantısı gösterilir.
- Favoriler `catalogId` + anlık görüntü saklar. Eski (Claude üretimi) favoriler
  `legacy: true` olarak kalır ve "Bu kayıt eski sürümden" notuyla gösterilir.
- "Aradığın parfüm yok mu? Öner" formu.
- Bulucudaki eski "3 ücretsiz arama / 20 arama" yazıları yeni limitlere bağlanır.

### Admin paneli

- Katalog sayfası katalog kayıtlarını ve kaynaklarını gösterir; kayıt gizleme.
- Yeni "Öneriler" sayfası: onay/ret.

### Testler

- Saf modüller (normalize, merge, rank, adaptör ayrıştırıcıları) için birim testleri; adaptör
  testleri kaydedilmiş örnek yanıtlarla (fixture).
- Yeni koleksiyonlar için kural testleri.
- `test:contract`: GitHub Actions'ta haftalık ve elle çalışan, gerçek Scento ve Perfume Picks'e
  birkaç istek atan, biçimi doğrulayan ve yanıtları artifact olarak kaydeden iş. PR CI'ını
  dış servislere bağımlı yapmamak için ayrı tutulur.

## Kısıtlar

- Para yok: Firebase ücretsiz kotası; kaynak istekleri sınırlı ve önbellekli.
- Bu oturum Scento ve Perfume Picks'e erişemiyor (ağ izin listesi). İlk adaptör sürümleri
  dokümantasyona göre yazılır, contract test ilk çalıştığında gerçek yanıtlarla düzeltilir.
- `noteIds array-contains-any` en fazla 30 değer alır (Firestore sınırı) — Bulucu zaten bunun altında.

## Uygulayıcıya bırakılanlar

Slug kuralının ayrıntıları, önbellek süresi (7 gün önerisi), yeniden deneme sayıları, admin
sayfalarının görünümü, ilk nota sözlüğünün kapsamı (Bulucudaki mevcut ~60 nota + yaygın eş anlamlılar).

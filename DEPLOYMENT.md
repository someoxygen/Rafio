# Yayın: Cloudflare Pages + Deplexo + Nile

Vue, .NET 10 ve mevcut JWT sistemi korunur. Canlıda PostgreSQL, yerelde varsayılan
SQL Server kullanılır. Bu rehber yeni bir Nile veritabanıyla başlar. Hesaplar oluşturulmadı,
uzak veritabanına bağlanılmadı; uygulama henüz yayınlanmadı.

## 1. Hazırlık

Repository kökünde PowerShell:

```powershell
dotnet tool restore
dotnet restore backend/ProductStorageAPI/ProductStorageAPI.slnx
dotnet test backend/ProductStorageAPI/ProductStorageAPI.slnx -c Release
```

Değişiklikleri kendi GitHub repository'ne commit/push et. Gerçek bağlantı dizesi ve
JWT anahtarı Git'e eklenmemeli. `deploy.env.example` yalnızca örnektir.

## 2. Nile veritabanı

1. https://console.thenile.dev üzerinden workspace ve yeni veritabanı oluştur.
2. Ücretsiz planın kota/aşım davranışını panelde kontrol et; otomatik ücretli yükseltme seçme.
3. Connect bölümünden PostgreSQL host, port, database, username ve password bilgilerini al.
   Nile yönetim API token'ı yerine veritabanı kimlik bilgilerini kullan.
4. Npgsql bağlantı dizesini şu formatta hazırla:

```text
Host=<HOST>;Port=<PORT>;Database=<DATABASE>;Username=<USERNAME>;Password=<PASSWORD>;SSL Mode=VerifyFull;Maximum Pool Size=5;Minimum Pool Size=0;Timeout=15;Command Timeout=30
```

Host/portu panelden al; `postgresql://...` URL'sini doğrudan yapıştırma. Noktalı virgül
içeren parolayı çift tırnakla çevrele; paroladaki çift tırnakları iki kez yaz.
Sertifika hatasında host/CA ayarını kontrol et; SSL'i kapatma.

Nile'da standart **shared tables** kullanılır. `Users`/`Products` tablolarına `tenant_id`
eklenmez, Nile Auth kurulmaz. İzolasyon mevcut JWT ve API UserId filtreleriyle sağlanır.
Veritabanı parolası hiçbir zaman Vue'ya verilmez.

## 3. Şemayı oluştur

Nile, EF Core'un `LOCK TABLE` migration kilidini reddettiği için bu ortamda
`dotnet ef database update` veya uygulamanın `--migrate` modunu kullanma.
EF tarafından üretilen SQL dosyasıyla kontrollü kurulum yap:

1. Nile → `rafiodb` → Query DB ekranında mevcut tabloları kontrol et:

```sql
SELECT table_name FROM information_schema.tables
WHERE table_schema = 'public'
  AND table_name IN ('Users', 'Products', '__EFMigrationsHistory');
```

2. `Users` ve `Products` yoksa `deployment/nile-initial.sql` içindeki komutları
   sırayla, her seferinde editörde yalnız bir komut olacak şekilde çalıştır.
   Dosyada yorum ve transaction komutları yoktur; web editörünün çoklu komut
   ayrıştırmasına veya farklı çalıştırmalar arasında aynı oturumu korumasına güvenilmez.
   Boş bir `__EFMigrationsHistory`
   tablosu önceki başarısız denemeden kalmış olabilir; bunu silmek gerekmez.
   History tablosunda kayıt varsa veya uygulama tabloları varsa ilk kurulum
   dosyasını tekrar çalıştırma; önce hangi migration'ın uygulandığını doğrula.
3. Aynı anda başka migration/kurulum çalıştırma. Bu adımlar tek bir transaction
   oluşturmaz; başarılı komutlar kalıcıdır. Hata olursa dur, tablo silme veya
   dosyayı baştan çalıştırma. Mevcut şemayı incele ve başarısız adımdan devam et.
   Migration geçmişine INSERT komutunu yalnız tüm tablo ve indeksler başarıyla
   oluşturulduktan sonra çalıştır.
4. Başarılı sonuçtan sonra doğrula:

```sql
SELECT * FROM "__EFMigrationsHistory";
SELECT count(*) FROM "Users";
SELECT count(*) FROM "Products";
```

PostgreSQL migration'ları SQL Server migration'larından ayrıdır. Normal API başlangıcı
şemayı değiştirmez. Gelecekteki güncellemelerde yedek al ve en son uygulanmış
migration'dan hedef migration'a SQL üret; ilk kurulum dosyasını tekrar uygulama:

```powershell
dotnet ef migrations script <SON_UYGULANAN_MIGRATION> <HEDEF_MIGRATION> --context PostgresDbContext --project backend/ProductStorageAPI/ProductStorageAPI --output artifacts/nile-schema.sql
```

**Mevcut veriler:** Bu işlem SQL Server kayıtlarını taşımaz. Yeni başlangıçta canlı
sitede yeni hesap açılır. Eski veriler gerekliyse canlı kayıt almadan önce SQL Server
yedeği al; önce Users, sonra Products aktarılmalı. ID, PasswordHash ve UserId ilişkileri
korunmalı; parolalar yeniden hash'lenmemeli. Kaynak tarihlerin saat dilimi belirlenip UTC'ye
çevrilmeli, PostgreSQL identity sequence'leri en büyük ID'ye ayarlanmalı. Kayıt sayıları,
sahiplik ve giriş doğrulanmalı. SQL Server/PostgreSQL harf duyarlılığı farklı olabilir.
Otomatik veri aktarımı yapılmadı; yerel veritabanına dokunulmadı.

## 4. JWT anahtarı üret

```powershell
$keyBytes = New-Object byte[] 48
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
$rng.GetBytes($keyBytes)
[Convert]::ToBase64String($keyBytes)
$rng.Dispose()
Remove-Variable keyBytes, rng
```

Çıktıyı Deplexo `Jwt__Key` alanına kaydet. Her deploy'da değiştirme; değiştirmek mevcut
oturumları geçersiz kılar. Development örnek anahtarını canlıda kullanma.

## 5. Deplexo

1. https://deplexo.com üzerinden GitHub repository'ni bağla, Free web app oluştur.
2. Build yöntemi **Dockerfile**, kök dizin `.`, dosya `Dockerfile` seç.
3. `deplexo.yaml` portu **8080** tanımlar. Panelde çelişen build/run override'larını kaldır.
   Dockerfile varsayılan başlangıcını kullan: `dotnet ProductStorageAPI.dll`.
4. Runtime environment/secrets alanına şunları ekle:

| Değişken | Değer |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `Database__Provider` | `PostgreSQL` |
| `ConnectionStrings__DefaultConnection` | 2. adımdaki gerçek bağlantı dizesi |
| `Jwt__Key` | 4. adımda ürettiğin anahtar |
| `Jwt__Issuer` | `Rafio.Api` |
| `Jwt__Audience` | `Rafio.Web` |
| `Jwt__ExpiresInMinutes` | `60` |
| `Cors__AllowedOrigins__0` | `https://<pages-proje-adin>.pages.dev` |

CORS adresinin sonunda `/` veya yol olmamalı. Pages adresin henüz kesin değilse
planladığın adresi gir, 6. adımdan sonra gerçek adresle güncelleyip API'yi yeniden deploy et.

5. Deploy et ve HTTPS API adresini kaydet.
6. `/health` adresinde HTTP 200 / `status: ok` beklenir.
7. `/health/ready` adresinde HTTP 200 / `status: ready` beklenir; gerçek tablo erişimini
   kontrol eder. 503 ise bağlantı, SSL veya migration eksiktir.
8. Panelde health check alanı varsa `/health` seç.

Dockerfile root olmayan kullanıcı ve düşük bellek için workstation GC kullanır.
**128 MB'a sığma garantisi yoktur.** Giriş/kayıt/ürün işlemleri sırasında bellek ve
restart loglarını kontrol et. OOM/137 oluşursa ücretsiz plan yeterli olmayabilir.
Ücretli plana otomatik geçme. Docker kurulu bir bilgisayarda ön test:

```powershell
docker build -t rafio-api .
# deploy.env.example dosyasından artifacts/deplexo.env oluştur; gerçek değerleri yerelde yaz.
# artifacts/ Git tarafından dışlanır; bu dosyayı paylaşma.
docker run --rm --name rafio-api --memory=128m --cpus=0.25 --read-only --tmpfs /tmp:rw,noexec,nosuid,size=16m --env-file artifacts/deplexo.env -p 8080:8080 rafio-api
```

Ayrı terminalde `docker stats rafio-api` ile izle. Deplexo disk/imaj/build kotaları ayrıca
kontrol edilmeli. `--migrate` modu standart PostgreSQL/SQL Server için vardır;
Nile'da kilit uyumsuzluğu nedeniyle 3. adımdaki SQL dosyası yöntemini kullan.

## 6. Cloudflare Pages

Workers & Pages bölümünde **Pages** Git entegrasyonunu seç ve repository'ni bağla.
Burada Worker API oluşturulmaz; yalnız Vue statik dosyaları yayınlanır.

| Ayar | Değer |
| --- | --- |
| Production branch | Yayınlayacağın branch |
| Root directory | `frontend/product-storage-ui` |
| Build command | `npm ci && npm run build` |
| Output directory | `dist` |
| `NODE_VERSION` | `24.12.0` veya uyumlu daha yeni Node 24 |
| `VITE_API_URL` | `https://<deplexo-api-adresi>/api` |

Deploy et. Gerçek Pages origin'ini Deplexo CORS değişkenine yazıp API'yi yeniden başlat.
`VITE_API_URL` build sırasında JS içine yazılır; değişirse frontend yeniden yayınlanmalı.
`VITE_` değişkenleri herkese açıktır; JWT/DB sırlarını buraya koyma.
Pages, kökte `404.html` yoksa SPA adresleri için otomatik olarak `index.html` sunar.
`/* /index.html 200` kuralını `_redirects` dosyasına ekleme; Workers yayınında döngü hatası verir.
Özel domain için `Cors__AllowedOrigins__1=https://<domain>` eklenebilir.
Preview adreslerine canlı API erişimi otomatik verilmez.

### Mevcut Cloudflare Workers projesiyle devam etme

Workers üzerinden de yalnızca Vue statik dosyalarını yayınlayabilirsin; .NET API
Deplexo'da kalır. `frontend/product-storage-ui/wrangler.jsonc`, `dist` dizinini ve SPA
fallback davranışını tanımlar. Vite eklentisi veya Worker sunucu kodu gerekmez.

| Ayar | Değer |
| --- | --- |
| Root directory | `frontend/product-storage-ui` |
| Build command | `npm ci && npm run build` |
| Deploy command | `npx wrangler deploy` |
| `NODE_VERSION` | `24.12.0` veya uyumlu daha yeni Node 24 |
| Build variable `VITE_API_URL` | `https://<deplexo-api-adresi>/api` |

Worker adı `rafio` olmalı; başka ad kullanırsan `wrangler.jsonc` içindeki adı da değiştir.
Yayın sonrası Cloudflare'ın verdiği gerçek `https://...workers.dev` origin'ini
Deplexo `Cors__AllowedOrigins__0` değerine yaz ve API'yi yeniden başlat.
Pages'e özgü `pages.dev` örneğini bu akışta kullanma.

## 7. Son kontroller

1. `/health` ve `/health/ready` HTTP 200 olmalı.
2. Vue üzerinden hesap oluştur, çıkış yap, tekrar giriş yap.
3. Ürün ekle/düzenle, sayfayı yenile; fiyat ve stok korunmalı.
4. İkinci hesap aç; ilk hesabın ürünlerini görememeli.
5. `/products` adresinde sayfayı yenile; 404 olmamalı.
6. API yeniden deploy edildiğinde ürünler Nile'da korunmalı.
7. 20–30 dakika sonra tekrar dene; bellek/restart loglarını kontrol et.

- CORS hatası: Tam origin, https ve alt alan adını kontrol et.
- 401: JWT ayarlarını kontrol et, yeniden giriş yap.
- 503 readiness: Nile bağlantısı veya şema eksikliği.
- `DISCARD is not supported`: Nile uyumluluğu için bağlantı havuzu kodda
  `Pooling=false` olarak kapatılır; hem API hem migration ve EF'nin kopyaladığı
  bağlantılara uygulanır. Her bağlantı açılışında ek gecikme olabilir.
  `Maximum Pool Size` bu modda eşzamanlı bağlantı sayısını sınırlamaz.
  `No Reset On Close=true` ile oturum durumunu kullanıcılar arasında taşımak yerine
  fiziksel bağlantı kapatılır. Güncel kodu Deplexo'ya da yayınla.
- `LoadBackendTypes` sırasında timeout: Npgsql tür kataloğu keşfi bu projede
  `NilePostgresOptions.Configure` ile hem migration hem API için kapatılmıştır.
  Güncel kodla yeniden derleyip dene. Yerleşik PostgreSQL türleri kullanılır;
  ileride custom enum/composite/extension türleri eklenirse bu ayar yeniden incelenmeli.
  Bu, logda takılan sorguyu atlayan bir uyumluluk önlemidir; canlı Nile üzerinde
  başarı doğrulanmadan bağlantının düzeldiği varsayılmamalı.
- 502/137/restart: Portu, başlangıç hatasını ve RAM limitini kontrol et.

## Yerel geliştirme ve doğrulama kapsamı

SQL Server + `dotnet run --launch-profile http` korunur. İki context bulunduğu için
SQL Server migration komutlarına `--context AppDbContext` ekle.
Development ayarları localhost CORS ve yalnız geliştirme için örnek anahtar içerir.

SQLite testleri gerçek JWT/sahiplik, CORS ve tarih davranışını doğrular. PostgreSQL
testi SQL üretimi ve model tutarlılığını kontrol eder; canlı Nile testi değildir.
Docker kurulu olmadığı için container build/RAM testi bu ortamda yapılamadı.

Resmi kaynaklar:

- https://deplexo.com/docs
- https://www.thenile.dev/docs/getting-started/languages/sql
- https://developers.cloudflare.com/pages/get-started/git-integration/
- https://www.npgsql.org/efcore/release-notes/10.0.html

# Bilişim Sınıfı Yönetim Sistemi (`SinifYonetim`)

Bilişim sınıfları ve bilgisayar laboratuvarları için geliştirilmiş, **web sitesi veya tarayıcı kullanmayan**, tamamen iki ayrı bağımsız Windows masaüstü `.exe` dosyasından oluşan yerel ağ (LAN) tabanlı sınıf yönetim uygulamasıdır.

## Hazır Çalıştırılabilir Dosyalar (`Dist/`)

Her iki uygulama da **self-contained single-file (.NET 9 win-x64)** olarak paketlenmiştir; öğrenci veya öğretmen bilgisayarlarında ek runtime kurulumu gerektirmez.

- **`Dist/OgretmenPaneli.exe`** — Öğretmen masaüstü uygulaması. Yerel ağdan (`0.0.0.0:8080`) öğrenci WebSocket bağlantılarını kabul eder ve doğrudan kendi Windows penceresi içinde tüm sınıfı canlı olarak izler, yönetir ve süreçleri kontrol eder (hiçbir web sayfası sunmaz).
- **`Dist/OgrenciIstemci.exe`** — Öğrenci istemcisi. Sistem tepsisinde görünür bir simgeyle çalışır, öğretmen bilgisayarını ağda otomatik keşfeder (veya verilen IP'ye bağlanır) ve komutları dinler.
- **`Dist/GuvenlikDuvariAc.bat`** — Öğretmen bilgisayarında TCP `8080` ve UDP `45123` portlarını Windows Güvenlik Duvarı'nda açmak için yardımcı betik.
- **`Dist/student-config.ornek.json`** — Toplu dağıtım için örnek taşınabilir öğrenci yapılandırma dosyası (`student-config.json` adıyla `OgrenciIstemci.exe` yanına konabilir).

## Özellikler

1. **Saf Masaüstü Uygulaması (Web Sitesi Yok)**
   - Öğretmen paneli tamamen yerel Windows (WinForms) masaüstü arayüzüdür; tarayıcı açmaz, HTTP web arayüzü barındırmaz.
2. **Canlı Ekran İzleme (Adaptif Akış)**
   - Tüm sınıfı aynı anda canlı önizleme ızgarasında (1 FPS) izleme.
   - Bir öğrenciye tıklandığında açılan izleme penceresinde otomatik olarak yüksek çözünürlüklü, akıcı (12 FPS) canlı akışa geçiş.
3. **Uzaktan Ekran Yönetimi (Fare & Klavye)**
   - İzleme penceresinde `Uzaktan Kontrol: AÇIK` anahtarı ile gerçek zamanlı fare (hareket, sol/sağ/orta tıklama, kaydırma) ve klavye kontrolü.
   - Türkçe karakter (`ğ, ü, ş, ı, İ, ö, ç`) desteği, doğrudan metin gönderme kutusu ve hızlı kısayollar (`Alt+Tab`, `Win+D`, `Esc`, `Alt+F4`).
4. **Çalışan İşlem (Process) Yönetimi & Şüpheli Uygulama Engelleme**
   - Öğrencide çalışan tüm işlemleri (uygulama adı, pencere başlığı, PID, RAM kullanımı) canlı listeleme, filtreleme ve tek tıkla kapatma.
   - Özelleştirilebilir **Şüpheli / Yasaklı Anahtar Kelime Listesi** (hem işlem adına hem pencere başlığına göre eşleştirme).
   - Şüpheli uygulama tespit edildiğinde kart üzerinde kırmızı uyarı, tek tıkla kapatma veya **Tüm Sınıfta Şüphelileri Kapat** komutu.
   - **Otomatik Şüpheli Engelleme (Sınav Modu):** Açıldığında listedeki uygulamalar tespit edildiği anda otomatik kapatılır ve Olay Günlüğü'ne kaydedilir.
   - **Sistem Koruması:** `csrss`, `winlogon`, `svchost`, `explorer` gibi kritik Windows işlemleri ve istemcinin kendisi yanlışlıkla kapatmaya karşı korumalıdır.
5. **Sınıf Kontrol Araçları & Güvenlik**
   - Tek öğrenci veya tüm sınıf için **Ekran Kilitleme / Kilidi Açma** (bağlantı koparsa öğrencinin ekran kilidi otomatik açılır; yerel acil çıkış kısayolu: `Ctrl+Alt+Shift+U`).
   - Tek öğrenci veya tüm sınıfa **Duyuru Gönderme** ve **Web Sitesi Açma**.
   - **Otomatik LAN Keşfi (UDP 45123)** ve **Sınıf PIN Kodu** doğrulaması (varsayılan `1234`).

## Kaynak Koddan Derleme ve Test

```powershell
# Çözümü derle
dotnet build SinifYonetim.sln -c Release

# Otomatik birim ve uçtan uca (E2E) testleri çalıştır
dotnet run --project Tests\SinifYonetim.Tests\SinifYonetim.Tests.csproj -c Release
```

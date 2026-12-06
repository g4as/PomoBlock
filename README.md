# PomoBlock

Mola vermeyi unutanlar için Windows'ta çalışan bir Pomodoro sayacı. Çalışma süresi (varsayılan **20 dakika**) bitince ekran **1 dakika** boyunca siyah bir kilit ekranıyla kapanır. Bu sürede ekranda yalnızca geri sayım görünür; klavye ve fare çalışmaz, uygulama kapatılamaz.

## Özellikler

- Çalışma süresi ve kilit süresi ayarlanabilir (varsayılan 20 dk / 60 sn)
- Kilit ekranı: tam ekran, siyah arka plan, büyük geri sayım, **tüm monitörlerde**
- Kilit sırasında:
  - Bütün tuşlar ve fare engellenir (Alt+Tab, Alt+F4, Win tuşu, Ctrl+Esc, Ctrl+Shift+Esc dahil)
  - Görev Yöneticisi kapatılır ve açılması engellenir
  - Ctrl+Alt+Del menüsündeki *Kilitle*, *Oturumu kapat*, *Parolayı değiştir* ve *Görev Yöneticisi* seçenekleri gizlenir
- Kilitlemeden 30 saniye önce bildirim gelir, işini kaydedebilirsin
- Kilitten sonra yeni tur otomatik başlar (istersen kapatabilirsin)
- Tek `.exe` dosyası; kurulum ve ek çalışma zamanı gerekmez (Windows'taki .NET Framework 4 yeterli)

## Kullanım

1. [Releases](../../releases) sayfasından `PomoBlock.exe` dosyasını indir ya da aşağıdaki gibi kendin derle.
2. Çalıştır. Yönetici izni (UAC) istenir. İzin verirsen Görev Yöneticisi ve Ctrl+Alt+Del koruması da devreye girer. İzin vermezsen uygulama yine çalışır, ama bu iki koruma olmadan.
3. **Başlat**'a bas.

Denemek için test modu var: 5 saniye çalışma, ardından 10 saniye kilit.

```powershell
.\bin\PomoBlock.exe --test
```

## Derleme

Visual Studio veya .NET SDK gerekmez:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Çıktı: `bin\PomoBlock.exe`

## Güvenlik ağları

Bir hata yüzünden bilgisayarın kilitli kalmaması için:

- Kilit, sayaçtan bağımsız bir zamanlayıcıyla süre dolduktan en geç 5 saniye sonra açılır. Arayüz donsa bile 10 saniye daha geçince süreç kendini kapatır.
- Değiştirilen kayıt defteri değerlerinin eski hâli `HKCU\Software\PomoBlock\PolicyBackup` altına yedeklenir ve kilit bitince aynen geri yüklenir.
- Uygulama kilit sırasında çökerse (ya da bilgisayar kapanırsa) ayarlar, PomoBlock bir sonraki açılışta geri yüklenir. O ana kadar Görev Yöneticisi kapalı kalır; düzeltmek için PomoBlock'u bir kez açıp kapatman yeterli.

## Sınırlamalar (dürüst olalım)

Normal bir Windows uygulamasının engelleyemeyeceği bazı şeyler var:

- **Ctrl+Alt+Del** Windows'un kendisi tarafından işlenir; hiçbir uygulama onu engelleyemez. PomoBlock bu menüdeki seçeneklerin çoğunu gizler, ama menü yine açılır ve sağ alttaki **güç düğmesi** (yeniden başlat/kapat) kalır.
- Bilgisayarın fiziksel **güç düğmesi**.
- Yönetici izni verilmezse Görev Yöneticisi koruması çalışmaz.

Yani 1 dakikadan kaçmanın tek yolu bilgisayarı yeniden başlatmak. Bu da muhtemelen 1 dakikadan uzun sürer. 🙂

## Lisans

[MIT](LICENSE)

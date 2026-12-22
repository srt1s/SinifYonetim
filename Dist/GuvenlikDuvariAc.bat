@echo off
chcp 65001 >nul
echo =========================================================
echo  Bilisim Sinifi Yonetim Sistemi - Guvenlik Duvari Ayari
echo =========================================================
echo.
echo Bu islem YALNIZCA Ogretmen bilgisayarinda ve Yonetici olarak calistirilmalidir.
echo TCP 8080 (Ogrenci baglantisi) ve UDP 45123 (Otomatik LAN kesfi) portlari acilacaktir.
echo.

net session >nul 2>&1
if %errorlevel% neq 0 (
    echo [HATA] Lutfen bu dosyaya sag tiklayip "Yonetici olarak calistir" secin.
    pause
    exit /b 1
)

netsh advfirewall firewall delete rule name="SinifYonetim-TCP-8080" >nul 2>&1
netsh advfirewall firewall delete rule name="SinifYonetim-UDP-45123" >nul 2>&1

netsh advfirewall firewall add rule name="SinifYonetim-TCP-8080" dir=in action=allow protocol=TCP localport=8080 profile=private,domain
netsh advfirewall firewall add rule name="SinifYonetim-UDP-45123" dir=in action=allow protocol=UDP localport=45123 profile=private,domain

echo.
echo [TAMAM] Guvenlik duvari kurallari eklendi.
pause

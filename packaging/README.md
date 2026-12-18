# İsteğe bağlı bildirim erişimi

Windows 11 için yerel test paketini `.\packaging\Build-Msix.ps1 -UnsignedTest` ile oluşturabilirsiniz. Çıktı `src/GlassIsland.App/bin/msix/GlassIsland-x64-test.msix` dosyasıdır. Bu seçenek yalnızca paket üretir. Microsoft'un [imzasız MSIX testi](https://learn.microsoft.com/windows/msix/package/unsigned-package) için ayrı yayıncı kimliği kullanır. Bu pakete imza atmayın. Kurulumu yönetici yetkisi gerektirir ve tüm kullanıcıları etkiler. Dağıtım için aşağıdaki imzalı sürümü kullanın.

Windows x64, .NET 8 SDK ve Windows SDK ile proje kökünden PowerShell'de çalıştırın.

~~~powershell
.\packaging\Build-Msix.ps1 -Publisher 'CN=GlassIsland'
~~~

Yayıncı değerini imza sertifikasının Subject alanıyla birebir eşleştirin. Gerekirse MakeAppx.exe yolunu -MakeAppx ile verin. Betik src/GlassIsland.App/bin/msix/GlassIsland-x64-unsigned.msix paketini ve aynı dizinde derleme dosyalarını üretir. İmzalama veya kurulum yapmaz.

Paketi güvenilen bir sertifikayla imzalayıp yükledikten sonra açık GlassIsland örneklerini kapatın ve paketli uygulamayı Başlat menüsünden çalıştırın. Bildirimlere erişim kullanıcı iznine bağlıdır. Manifestteki [userNotificationListener](https://learn.microsoft.com/en-us/uwp/schemas/appxpackage/uapmanifestschema/element-uap3-capability-manual) bildirimi tek başına izin vermez.

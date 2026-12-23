# S7 bildirim süresi kontrolü

Kontrollü dev profilinde her koşunun güvenlik denetimi tamamlandıktan sonra çalışır.
Önceki k6, Grafana, ELK, alıcı grubu ve kuyruk kontrollerinin tümü ayrıca zorunludur.
Bu komut kendi başına dağıtım veya yük başlatmaz.

    python3 delivery_gate.py "$TRIAL" --tag "$VERIFIED_DEV_IMAGE_TAG"
    python3 -m unittest test_delivery_gate

Her dizinde tek bir run-100.json, audit-100-*.json ve delivery-stages.json gerekir.
Aynı koşu kimliği ve doğrulanmış dev etiketiyle 100 sanal kullanıcı, 300 talep,
10 bağlantı, 750m bildirim CPU limiti, talep başına dört uygulama içi kayıt ve
dış gönderimi engellenmiş dört e-posta beklenir. Yalnızca izole dev test verisi kullanılır.

FirstCreatedMs dizisi örnek sayısı, p50, p95 ve p99 değerlerini milisaniye olarak taşır.
Her örnek talebin PublishedAt değeri ile ilk başarılı uygulama içi kaydın CreatedAt
değeri arasındaki farktır. Telefona ulaşma süresi bu ölçümün dışındadır. 15 saniyelik
geçici p99 sınırı, karşılaştırma koşusundaki 14,87 saniye yukarı yuvarlanarak seçildi.

Çıkış 0 bu ek kontrolün geçtiğini, 1 gecikme sınırının aşıldığını, 2 kanıt eksikliği
veya uyumsuzluğunu gösterir. Her koşuyu bağımsız değerlendirin. Bir başarısızlığı
üç koşunun medyanıyla gizlemeyin.

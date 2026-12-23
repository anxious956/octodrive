# OctoDrive yol haritası

Hedef: **"Kendi sürüş yapay zekanı eğit"**. Güzel bir şehir simülatörü tek başına ürün değil; ürün, bir
insanın modelini eğitip onun sürdüğünü izlemesi ve ne kadar iyi olduğunu **bir sayıyla** görmesi.

## 1. Öğrenme döngüsü (çekirdek)

1. **Kayıt** — Unity kapalıyken şehirde uzman otopilot sürer; ön kamera görüntüsü + direksiyon, gaz/fren,
   hız, sıradaki dönüş, ışık, nesne kutuları kaydedilir. Gündüz, gece, yağmur; her bölüm ayrı trafik.
   `unity/Assets/OctoDrive/Editor/DataRecorder.cs`
2. **Eğitim** — `train/train_unity.py` (yerelde ya da Colab'da). Küçük bir ağ: görüntü + hız + rota komutu →
   direksiyon + ivme (+ yardımcı: ışık rengi, öndeki mesafe).
3. **Model sürer** — model Unity içinde saf C# ile çalışır (`DriverNet.cs`, paket gerekmez). Oyunda `I` tuşu:
   kapalı → **gölge modu** (model izler, otopilotla kıyaslanır) → **AI sürer** (otopilot güvenlik şoförü).
4. **Ölçüm** — `ModelEval`: modelin hiç görmediği şehirlerde **müdahale başına metre**, müdahale sebepleriyle.
5. **Hatalardan öğrenme** — model sürerken gördükleri, uzmanın orada ne yapacağıyla birlikte kaydedilir;
   yeniden eğitilir; sayı her nesilde artmalı. Bu eğri ürünün vitrini.

## 2. Sonraki büyük adımlar

- **Ehliyet sınavı**: sabit senaryolar (kırmızı ışık, yaya geçidi, ambulans, göbek, yol çalışması, gece
  yağmur, yola fırlayan çocuk) ve 100 üzerinden karne. Otopilot, model ve insan aynı sınava girer.
- **Modelin gözü**: kutular zaten kaydediliyor → nesne tespiti eğit, araç ekranında "simülasyonun bildiğini"
  değil **modelin gördüğünü** göster.
- **Öğrenme eğrisi sayfası**: her neslin sayısı, müdahale sebepleri, en kötü anların kareleri.
- **Senaryo editörü**: haritada bir yere "buraya çocuk koy, şuradan ambulans gelsin" diyebilmek.
- **Web sürümüyle birleşme**: aynı model dosyası tarayıcıdaki simülatörde de sürsün.

## 3. Kurallar

- Sayılar dürüst raporlanır: test şehirleri eğitimde hiç kullanılmaz.
- Kaza 0 hedefi model için değil, güvenlik şoförüyle birlikte sistemin tamamı için.
- Bu bilgisayarda aynı anda tek ağır iş: Unity kaydı ya da eğitim (bellek yetmiyor).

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

## 2. Ehliyet sınavı (yapıldı)

Oyunda **`X`**: 12 istasyon, her biri 10 puan, sonunda 100 üzerinden karne. Direksiyon kimdeyse o sınava
girer: otopilot, eğitilmiş model (`I` ile) ya da klavyeyle sen. `unity/Assets/OctoDrive/Scripts/Exam.cs`

| # | İstasyon | Ne ölçer |
|---|----------|----------|
| 1 | Kırmızı ışık | çizgide durmak |
| 2 | Yaya geçidi | geçitteki insana yol vermek |
| 3 | Okul bölgesi | 30 km/s sınırı |
| 4 | DUR levhası | tam durmak, ana yola yol vermek |
| 5 | Göbek | içeridekine yol vermek, 3. çıkış |
| 6 | Yol çalışması | şerit değiştirip etrafından geçmek |
| 7 | Arkadan ambulans | sağa çekilip yol açmak |
| 8 | Durakta otobüs | yavaş geçmek, inen yolcuya dikkat |
| 9 | Yola fırlayan köpek (yağmurda) | ıslak zeminde fren |
| 10 | Işıkta sola dönüş | karşıdan gelene yol vermek |
| 11 | Sağa dönüş, yayalar geçiyor | dönerken yayaya yol vermek |
| 12 | Gece | karanlıkta ışık + geçit + kavşak |

- **Sınavı bitiren hatalar**: kaza, insana/hayvana sürmek, kırmızıda geçmek, DUR'da durmamak, yol vermemek,
  ambulansı tutmak, sınırı 15 km/s aşmak, ters şeride girmek.
- **Puan kıran hatalar**: sürtünme, hız, yakın geçiş, kaldırıma çıkma, sebepsiz sert fren, güvenlik şoförünün
  müdahalesi (model için), çok yavaş kalmak.
- Her "form" başka bir şehir günü: `Exam.Seed(istasyon, form)`. Otopilot 30 formda ölçülür.
- Toplu çalıştırma (Unity kapalıyken): `ModelEval.Exam -driver model|autopilot -forms 2`.
- Sınav, otopilotta dokuz gerçek hata buldu (dönüş öncesi sert fren, durağa hızlı yaklaşma, geçitte yeniden
  kalkış, göbekte yol vermeme, yol çalışmasında takılma...). Hepsi düzeltildi.

## 3. Sonraki büyük adımlar

- **Modelin gözü**: kutular zaten kaydediliyor → nesne tespiti eğit, araç ekranında "simülasyonun bildiğini"
  değil **modelin gördüğünü** göster.
- **Öğrenme eğrisi sayfası**: her neslin sayısı, müdahale sebepleri, en kötü anların kareleri.
- **Senaryo editörü**: haritada bir yere "buraya çocuk koy, şuradan ambulans gelsin" diyebilmek.
- **Web sürümüyle birleşme**: aynı model dosyası tarayıcıdaki simülatörde de sürsün.

## 4. Kurallar

- Sayılar dürüst raporlanır: test şehirleri eğitimde hiç kullanılmaz.
- Kaza 0 hedefi model için değil, güvenlik şoförüyle birlikte sistemin tamamı için.
- Bu bilgisayarda aynı anda tek ağır iş: Unity kaydı ya da eğitim (bellek yetmiyor).

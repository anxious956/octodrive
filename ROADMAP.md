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
4. **Ölçüm** — `ModelEval`: modelin hiç görmediği trafik ve rotalarda (sokaklar aynı şehir) **müdahale başına
   metre**, müdahale sebepleriyle. Yanında **taban**: model yok, direksiyon düz, gaz yok. Model bunu geçmiyorsa
   öğrenmemiştir.
5. **Hatalardan öğrenme** — model sürerken gördükleri, uzmanın orada ne yapacağıyla birlikte kaydedilir;
   yeniden eğitilir; sayı her nesilde artmalı. Bu eğri ürünün vitrini.

### Güvenlik şoförü neye karışır

Arabayı modelin istediği sürer (gazı, freni, direksiyonu kısılmaz). Otopilot şu durumlarda alır ve her biri
bir müdahale sayılır: fren yapmıyor, kalkmıyor (4 sn), şeridinden çıkıyor, dönüşünden çıkıyor, dönüşe hızlı
geliyor, yanlış yöne kırıyor. Ölçü sahte sürücülerle sınandı (4 sürüş × 3 dk, kaza 0):

| Direksiyondaki | Müdahale başına metre |
|---|---|
| Otopilotun kendi cevabı (tavan) | 947 |
| Hiç kalkmayan | 131 |
| Model yok (taban) | 37 |
| Hiç fren yapmayan | 21 |

İlk nesilde siren, DUR, YOL VER ve göbek otopilotun işidir: model bunlarda eğitilmez, müdahale sayılmaz,
süresi ayrı yazılır, ekranda "AUTOPILOT'S PART" görünür. Şerit değiştirme ayrı bir komuttur (sol/sağ).

### İkinci öğrenci: sayılardan süren model (Unity'siz)

Kamera modeli kayıt ve test için Unity ister (9 GB bellek); bu bilgisayarda o çoğu zaman yok, **kamera döngüsü bu
yüzden henüz hiç koşmadı**. O yüzden ikinci bir öğrenci var: resme değil arabanın **algıladığı 69 sayıya** bakar
ve direksiyonla pedalı verir.

**Model neyi kendi yapıyor, neyi hazır alıyor.** Sayılar otopilotun kendi kurallarıyla hazırlanır; hepsi aynı türden
değil (rapor sayfasında tablosu var): ham gözlem (yolun kıvrımı, hız, öndeki araç, ışık, levha, yaya, dur komutu),
rota ve manevra (nereye, hangi dönüş, hangi şerit: simülasyonun kararı), gözlemden sabit formülle hesap (her engel
için "durmak ne kadar sert fren ister") ve otopilotun hazır yargıları (kavşak dolu, karşıdan gelen kaç saniye uzakta,
levhada ne kadar öne çıkılır). Dönüşe ya da ana yola **ne zaman** çıkılacağına da simülasyon karar verir. Model
bunları uygulamayı öğrenir: ne kadar gaz, ne kadar fren, ne kadar direksiyon. "Kararı kendi veriyor" demek fazla
olur; ölçüsü aşağıdaki "ağ yok" satırı: aynı girdilerle bir saatte elle yazılmış kural da epey yol alıyor.

- `unity/Assets/OctoDrive/Scripts/Planner.cs` — girdiler (`Scene.Features`) ve ağ (`PlannerNet`, saf C#).
- `train/train_planner.py` — yalnızca numpy; 2×128 nöron, pedal için 8 "neden" çıkışının en küçüğü.
- `tools/headless/plan_loop.sh` — kayıt → eğitim → 16 test sürüşü → kendi sürerken kayıt (DAgger) → ... → sınav.
  5 tur yaklaşık bir saat, Unity kapalı. `plan_refs.sh`: karşılaştırma satırları. `plan_first.sh`: tek başına ölçü.
- `tools/plan_report.py` → `train/planner/report.html`.
- Oyunda: kamera modeli yoksa `I` tuşu bu modeli kullanır (`Resources/planner.bytes`).

Ölçüm (24 Aralık 2026, `plan_loop.sh` 5 tur; 16 test sürüşü × 5 dk, trafiği ve rotaları eğitimde yok; sürüşlerde
dakikada yaklaşık bir kez "dur" komutu verilir, o yüzden sayılar önceki ölçümlerle karşılaştırılamaz):

| Direksiyondaki | Müdahale başına metre | Müdahale |
|---|---|---|
| Model yok | 21 | 405 (8,6 km'de) |
| Tur 0 (yalnızca otopilotu izledi, 160 dk) | 260 | 80 (20,8 km'de) |
| Tur 1 (+ kendi sürdüğü 160 dk) | 448 | 47 (21,1 km'de) |
| Tur 2 | 609 | 35 (21,3 km'de) |
| Tur 3 | 683 | 30 (20,5 km'de) |
| Tur 4 | 755 | 28 (21,1 km'de) |
| Ağ yok: aynı girdilerle bir saatte elle yazılmış kural | 491 | 42 (20,6 km'de) |
| Otopilotun kendi cevabı (bu ölçünün tavanı) | 1.182 | 17 (20,1 km'de) |

- **Sınav, tek başına** (güvenlik şoförü yok, 15 istasyonun hepsi modelde): 10 formun **9 tanesini geçti**,
  ortalama 98,3. Önceki sürüm 80,7 ile her formdan kalıyordu (dur komutunu tanımıyor, kırmızıda geçiyor,
  kalkmıyordu). Güvenlik şoförüyle ortalama 94,0: orada her müdahale −2 puandır ve "öndeki araç ani fren"
  istasyonunda her formda bir müdahale alıyor (fren yapıyor ama otopilottan çeyrek saniye geç).
- **Tek başına, ilk ciddi hataya kadar** (`plan_first.sh`; güvenlik şoförü yok, başka hiçbir yerde kullanılmamış 48 sürüş, her biri ilk ciddi hatada ya da 30 dakikada biter): 313,9 km'de 17 sürüş hatayla bitti, yani **ciddi hata başına 18,5 km**; 31 sürüş 30 dakikayı hatasız bitirdi. Hatalar: kaza 10, önü boşken 20 sn kalkmama 3, kırmızıda geçme 3, bir arabanın önüne çıkma 1. Sınavı geçen model açık trafikte hâlâ güvenli değil: sınav 15 kısa sahne, bu ölçü saatlerce trafik.
- Güvenlik şoförüyle test sürüşlerinde kaza 0. Öğrenme sürüşlerinde 167 km'de 2 kaza: ikisi de ışık
  değişirken kavşağın içinde, ve ikisinde de otopilotun komutu modelinkiyle aynıydı (aşağıda "bilinen trafik kusuru").
- Kalan müdahalelerin yarısı şeritte 0,8 m kayma (otopilotun kendi cevabında da 11 kez oluyor), yarısı geç fren.

Bu sürümde düzeltilenler (hepsi sınavdaki ya da tek başına sürüşteki hatadan geriye gidilerek bulundu):

- **Kırmızıda geçme**: araba çizgiyi biraz geçmiş dururken model arkasında kalan ışığı görmüyordu; öndeki araç
  kalkınca o da kalkıyordu. Yeni girdi: "çizgiyi geçti, ışık yeşil değil".
- **Kalkmama**: kayıtlarda "duruyor ve bekliyor" satırı "duruyor ve kalkıyor" satırının 35 katıydı; kalkış satırları
  artık 6 kat ağırlıklı. Ayrıca kayıtların %11'i otopilotun kendi bölümlerindendi (DUR, göbek, siren) ve modele
  göremediği sebeplerle "dur" ya da "git" öğretiyordu; o satırlar artık eğitime girmiyor.
- **Dur komutu** ve **DUR / YOL VER levhası** artık modelin işi (girdileri var, kayıtlarda dur komutu veriliyor).
  DUR'da ne zaman çıkılacağına hâlâ simülasyon karar verir; model durmayı, saniyesini beklemeyi ve bakmak için öne
  çıkmayı öğrenir. Göbek ve siren hâlâ otopilotun.
- Aynı süreçte çalışan sürüşler arasında durağan durum sızıyor (bir sürüşün sonucu öncekilere bağlı): bir sürüşü
  yeniden üretmek için aynı tohum listesi aynı sırayla verilmeli.

Modelin kaçırdığı frenleri bulmanın yolu: `plan_try.sh` her "fren yapmadı" müdahalesinde otopilotun **neye**
fren yaptığını yazar (o araç olmasa fren yapmayacağı araç); `PLAN=record PWHY=1` otopilot dururken girdilerin
hiçbirinin "dur" demediği anları sayar. Bir de ölçüm kusuru bulunmuştu: model saniyede 5 cevap verir; dönüş iki
cevabın arasında başlayınca tam kırık direksiyonla bile 1,5 m açılıyordu. Artık dönüş başladığı ve dur dendiği
anda da cevap verir.

## 2. Ehliyet sınavı (yapıldı)

Oyunda **`X`**: 15 istasyon, her biri 10 puan, sonunda 100 üzerinden karne. Direksiyon kimdeyse o sınava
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
| 13 | Öndeki araç ani fren yapıyor | takip mesafesi, zamanında durmak |
| 14 | Sarı ışık, durmak için çok geç | panik fren yapmadan geçmek (çizgide durmak 6 m/s² ister) |
| 15 | Acil duruş | 40 km/s giderken ekranda "STOP!" çıkar: olabildiğince çabuk durmak, sonra devam etmek |

- **Geçmek için**: 15 istasyonun hepsi sürülmüş ve bitmiş, sınavı bitiren hata yok, en az 80 puan, hiçbir
  istasyon 5'in altında değil. Sürülmeyen istasyon 0 puandır (yarıda X: "tamamlanmadı").
- **Sınavı bitiren hatalar**: kaza, insana/hayvana sürmek, geçitteki yayanın önünden geçmek (5 km/s ile bile),
  kırmızıda geçmek, DUR'da durmamak, yol vermemek, ambulansın önünde 5 sn kalmak, sınırı 1 sn boyunca 15 km/s
  aşmak, ters şeride girmek, göbeği ters yönden dönmek, adanın üstünden geçmek.
- **Puan kıran hatalar**: sürtünme, hız, yakın geçiş, kaldırıma çıkma, önü boşken sert fren, önü boşken sınırın
  yarısının altında oyalanmak (5 sn −1, 10 sn −1, 20 sn −2), DUR çizgisini 1 m'ye kadar geçip durmak (−2),
  bir arabanın önüne çıkıp onu sert frene zorlamak (−3), "STOP!" denince geç durmak (−3 / −5).
- **Model için**: her güvenlik şoförü müdahalesi −2, ayrıca istasyon puanı modelin direksiyonda olduğu süre
  payıyla çarpılır. DUR, göbek, ambulans ve "STOP!" komutu kamera modeline öğretilmez; oralarda otopilot sürer, karne
  "tam sınav değil" der ve puan öğretilen istasyonlar üzerinden yazılır. Sayılardan süren modele dur komutu ve DUR
  öğretilir (göbek ve ambulans öğretilmez). Asıl sınav güvenlik şoförsüz olandır (`alone`).
- **Oyunda**: istasyon sürerken `N` (hava) ve `R` (ışınla) kapalı. Direksiyon el değiştirirse (bir sürüş tuşu
  ya da `M`): ilk 3 saniyede istasyon yeni sürücü için baştan başlar, sonrasında o istasyon 0 puan.
- Her "form" başka bir şehir günü: `Exam.Seed(istasyon, form)`. Otopilot 30 formda ölçülür.
- Toplu çalıştırma (Unity kapalıyken): `ModelEval.Exam -driver model|alone|none|autopilot -forms 2`
  (`alone`: model güvenlik şoförü olmadan; `none`: model yok, sınavın bedavaya verdiği puan).
- **Sınavın kendisi nasıl sınandı** (`tools/headless/exams.sh`): hiç kalkmayan, 5 km/s giden, hiç fren
  yapmayan, hep 60 giden ve trafiği görmeyen sürücülerin beşi de kalıyor (0, 23, 5, 59, 50 puan; hepsinde sınavı
  bitiren hata). Senaryolu sürücüler: adanın üstünden geçen, göbeği ters dönen, "STOP!"u duymayan kalıyor; bir
  arabanın önüne kıran −3, geç duran −5 alıyor; kurala uyan 10/10. Öğretilen istasyonlarda: otopilotun cevabını
  veren "model" 96,5; model yok 20; hiç fren yapmayan 21; model yok ve güvenlik şoförü de yok 9.
- Otopilot 30 formda: 30/30 geçti, ortalama 99,9.
- Sınav otopilotta on bir gerçek hata buldu (dönüş öncesi sert fren, durağa hızlı yaklaşma, geçitte yeniden
  kalkış, göbekte yol vermeme, yol çalışmasında takılma...). Hepsi düzeltildi. Son ikisi: kalabalık göbekte 30 sn
  giremeyince sola dönüşten vazgeçip sağdan çıkıyordu; duran bir engelin arkasından çıkarken arkadan 40 km/s ile
  gelen arabanın önüne burnunu sokuyordu (artık duruştan şerit değiştirirken arkada 5 sn boşluk arıyor).

## 3. Sonraki büyük adımlar

- **Bilinen trafik kusuru**: ana yoldaki araçlar, kavşağın öbür yanındaki geçitte yaya varken kavşağın içinde
  duruyor ve DUR'lu yan yolu kapatıyor (bir sürüşte 103 sn). "Kendi çizgisinde beklesin" kuralı denendi: o sürüşü
  46 sn'ye indirdi ama başka kavşakları kötüleştirdi (en uzun duruş gündüz 67 → 81 sn, gece 45 → 122 sn), geri
  alındı. Kuyruğu görmek için: `QROAD` (tools/headless/README.md).
- **Işık değişirken kavşak** (24 Aralık, modelin öğrenme sürüşlerinde iki kaza; ikisinde de otopilotun komutu
  modelinkiyle aynıydı): (1) sola dönüşünü kırmızıya kalmış bitiren arabaya, yeni yeşil yanan yoldan kalkan araç
  çarpıyor; (2) öndeki yavaş kuyruk yüzünden kavşağın içinde 2–3 m/s'ye düşmüş arabaya, yeşili yeni yanan yoldan
  13 m/s ile gelen motosiklet çarpıyor. Yeşil yanınca kavşağın boşalmasını beklemek trafiğin de otopilotun da
  kuralı olmalı; henüz değil.

- **Modelin gözü**: kutular zaten kaydediliyor → nesne tespiti eğit, araç ekranında "simülasyonun bildiğini"
  değil **modelin gördüğünü** göster.
- **Öğrenme eğrisi sayfası**: `tools/learn_report.py` nesilleri, tabanı, müdahale sebeplerini ve sınav
  karnelerini tek sayfaya yazar (`train/out-unity/report.html`). Eksik: en kötü anların kareleri.
- **Senin gibi süren yapay zeka**: 10 dakika senin sürüşünle son katmanları yeniden eğit; ikizin yanında
  sürsün, ikiniz de sınava girin. (Klavyeyle sürerken yol, yön ve şerit artık izleniyor: kayıt eklenecek.)
- **Sınava yeni istasyonlar**: park etmiş araçların arasından çıkan çocuk, itilince şeridi tutmak;
  istasyon başına 5 form ve "geçme oranı".
- **Senaryo editörü**: haritada bir yere "buraya çocuk koy, şuradan ambulans gelsin" diyebilmek.
- **Web sürümüyle birleşme**: aynı model dosyası tarayıcıdaki simülatörde de sürsün.

## 4. Kurallar

- Sayılar dürüst raporlanır: test sürüşlerinin trafiği ve rotaları eğitimde hiç kullanılmaz (301–308; sayılardan
  süren modelde eğitim 1001–1040 ve 2001–2340, test 9001–9016, sağlama 9101–9132 ve 9201–9232, tek başına 9301–9348);
  216–218 eğitim sırasında en iyi turu seçmek içindir, test değildir. Şehrin sokakları her sürüşte aynıdır.
- Kaza 0 hedefi model için değil, güvenlik şoförüyle birlikte sistemin tamamı için.
- Bu bilgisayarda aynı anda tek ağır iş: Unity kaydı ya da eğitim (bellek yetmiyor).

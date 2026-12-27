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
yüzden henüz hiç koşmadı**. O yüzden ikinci bir öğrenci var: resme değil arabanın **algıladığı 74 sayıya** bakar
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
  5 tur yaklaşık bir saat, Unity kapalı (`./plan_loop.sh out 7 5`: 5. turdan devam). `plan_refs.sh`: karşılaştırma satırları. `plan_first.sh`: tek başına ölçü.
- `tools/plan_report.py` → `train/planner/report.html`.
- Oyunda: kamera modeli yoksa `I` tuşu bu modeli kullanır (`Resources/planner.bytes`).

Ölçüm (27 Aralık 2026, `plan_loop.sh` 7 tur; 16 test sürüşü × 5 dk, trafiği ve rotaları eğitimde yok; sürüşlerde
dakikada yaklaşık bir kez "dur" komutu verilir; göbek de modele bırakılır, ilk beş tur onu hiç görmemişken bile;
hepsi aynı son derlemeyle ölçüldü):

| Direksiyondaki | Müdahale başına metre | Müdahale |
|---|---|---|
| Model yok | 22 | 423 (9,1 km'de) |
| Tur 0 (yalnızca otopilotu izledi, 160 dk) | 331 | 63 (20,8 km'de) |
| Tur 1 (+ kendi sürdüğü 160 dk) | 418 | 52 (21,7 km'de) |
| Tur 2 | 523 | 39 (20,4 km'de) |
| Tur 3 | 541 | 38 (20,6 km'de) |
| Tur 4 | 846 | 26 (22,0 km'de) |
| **Tur 5** (+ göbek, + dururken bulduğu anlar; seçilen model) | 1.202 | 18 (21,6 km'de) |
| Tur 6 | 964 | 22 (21,2 km'de) |
| Ağ yok: aynı girdilerle bir saatte elle yazılmış kural | 488 | 44 (21,5 km'de) |
| Otopilotun kendi cevabı (bu ölçünün tavanı) | 2.161 | 10 (21,6 km'de) |

- **Sınav, tek başına** (güvenlik şoförü yok, 15 istasyonun hepsi modelde): 10 formun **10 tanesini geçti**,
  ortalama 99,8 (önceki model: 10 formun 9'u, 98,3). Güvenlik şoförüyle ortalama 92,0: orada her
  müdahale −2 puandır.
- **Tek başına, ilk ciddi hataya kadar** (`plan_first.sh`; güvenlik şoförü yok, başka hiçbir yerde kullanılmamış 48 sürüş,
  her biri ilk ciddi hatada ya da 30 dakikada biter): 338,3 km'de 6 sürüş hatayla bitti, yani **ciddi hata başına
  56,4 km** (önceki model: 18,5 km); 42 sürüş 30 dakikayı hatasız bitirdi. Hatalar: önü boşken 20 sn kalkmama 3, kırmızıda geçme 2, bir arabanın önüne çıkma 1.
  Aynı sürüşlerde otopilotun kendi cevabı (saniyede 5 kez, modelin yerine): 351,9 km'de 3 hata, ciddi hata başına
  117,3 km (bir arabanın önüne çıkma 1, kaza 1, kırmızıda geçme 1). Bu ölçünün tavanı o; model tavanın yarısında, açık trafikte hâlâ güvenli değil.
  Her türden birinin izi sürüldü. "Kalkmama": sola dönüşün başından 1,4 m geride durmuş, yol açılınca orada kalmış
  (otopilot hep 0,3 m'de durur; model o yeri hiç görmedi). "Kırmızıda geçme": modelin değil otopilotun kuralının
  kusuru; sarıda tam 3 m/s² eşiğinde fren yaparken karar yarım saniye sonra "geç"e dönüyor, model de otopilotu
  harfiyen izliyor (otopilotun kendi cevabı da aynı hatayı yaptı). İkisi sıradaki iş.
- **Hangi tur kalacak**: test sürüşlerine bakarak değil, ayrı tutulan 32 sürüşte seçildi: tur 5 1.154 m, tur 6 941 m (iki ek turun ikincisi daha iyi çıkmadı). `train/planner/chosen.txt` seçileni söyler.
- **En dürüst sayı** (üzerinde hiçbir seçim yapılmamış 32 sürüş, güvenlik şoförüyle): müdahale başına **950 m** (41 müdahale, kaza 0); aynı sürüşlerde otopilotun kendi cevabı 1.300 m. Önceki model aynı kümede 690 m idi (o günkü derlemeyle; göbek otopilottaydı). Küme böylece iki kez koşuldu; ilkinde yalnızca toplamına bakılmıştı. Artık kullanılmış sayılır: sıradaki model yeni bir kümede (9401–9432) ölçülecek.
- Güvenlik şoförüyle test sürüşlerinde kaza 0 (seçilen modelde). Öğrenme sürüşlerinde 247 km'de 6 kaza; o sürüşlerde
  araba bilerek itiliyor (aşağıda); kazaların hepsi ilk üç turda, itme yumuşatıldıktan sonra yok.
- Kalan müdahalelerin çoğu geç fren (hareket eden öndeki araca çeyrek saniye geç), birkaçı şeritte 0,8 m kayma.

27 Aralık turunda eklenenler (hepsi tek başına sürüşteki ya da sınavdaki hatadan geriye gidilerek bulundu):

- **Kendi süpürdüğü yol**: tek başına sürüşte kazaların sebebi, araba yolundan yana kaymışken (geniş biten dönüş,
  duran minibüsün çevresinden dolanma) önündeki duran aracın girdilerde olmamasıydı. Otopilot orada "gövdeni
  direksiyonun gösterdiği yay boyunca süpür, bir şeye değecekse dur" kuralıyla fren yapıyor; o kural artık dört girdi.
- **Sarı ışık**: otopilot sarıda ancak 3 m/s² ile durabiliyorsa durur. Model eşiğin kıyısında önce fren yapıp sonra
  gaza basıyor, çizgiye kırmızıda varıyordu. Yeni girdi: "sarı: durmak için çok geç".
- **Seyrek durumlar öğretim kayıtlarına bilerek ekleniyor** (test sürüşlerine değil): öndeki aracın 7 m/s² ile
  durması, kırmızıda çizgiyi geçmiş durma (144 bin satırda 3 kez oluyordu), yönün 3–6° itilmesi, yanında duran bir
  araca doğru 7–10° itilmesi, ve arabanın hızının sıfırlanması. İtmeler "şeritten çıktı" müdahalesini 13'ten 3'e
  indirdi: model şeridin ortasından başka yer görmemişti, geri dönmeyi bilmiyordu.
- **Kalkmama**: model "duruyorum ve yakında yaya var" durumunu durmak için sebep sanıyordu (yaya geçtikten sonra
  20 saniyeden uzun duruyor, okul bölgesi istasyonunu bitiremiyordu). Hızın sıfırlandığı anlar kalkışı her türlü
  yerde gösteriyor; 5. turun test sürüşlerinde "kalkmadı" müdahalesi yok, okul bölgesi 10 formda da tam puan.
- **Göbek** artık modelin işi: girdileri yetiyordu (PWHY: açıklanmayan duruş 74'te 1), yalnızca o satırlar eğitime
  alınmıyordu. Öğretilmemişken tek başına sınavda göbekte duruyordu. Siren hâlâ otopilotun (girdisi yok).
- Öğrenme sürüşlerinde görülen iki "ışık değişirken kaza"dan biri trafiğin kusuruydu (aşağıda, düzeltildi), biri
  test düzeneğinin: "dur" komutu arabayı kavşağın içinde tutmuştu.

24 Aralık turunda düzeltilenler:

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
  "tam sınav değil" der ve puan öğretilen istasyonlar üzerinden yazılır. Sayılardan süren modele dur komutu, DUR
  ve göbek öğretilir (ambulans öğretilmez). Asıl sınav güvenlik şoförsüz olandır (`alone`).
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
- **Bilinen otopilot kusuru: sarı ışıkta karar değiştirme** (27 Aralık, modelin tek başına sürüşünde bulundu):
  otopilot sarıda "3 m/s² ile durabiliyorsam dururum" der ve bunu her adımda yeniden sorar. Tam eşikte fren
  yaparken gereken fren 3'ün bir tık üstüne çıkınca "geç"e döner; yarım saniye fren yapmış araba çizgiye
  kırmızıda varır (48 sürüşte model 2, otopilotun kendi cevabı 1 kez). Çare: karar sarı yandığı anda verilsin ve
  tutulsun (eşik, sarının her saniyesi için 0,8 m/s² yükselsin); denendi, o sürüşte araba çizgide duruyor.
  Regresyonu ve yeniden ölçümü sıradaki iş.
- **Dolu kavşağa hızla giren trafik** (27 Aralık, düzeltildi): araba karşı yakadaki geçitte biri var diye kavşağın
  içinde yavaşlamıştı; yeşili yeni yanan yoldan 13 m/s ile gelen motosiklet kavşağın boşalmasını beklemeden girdi ve
  çarptı. Trafiğin "kavşakta yolumu kesen biri varsa çizgide bekle" kuralı yalnızca çizgiye 15 m kala ve 4,5 m/s² ile
  durabiliyorsa bakıyordu; hızlı gelen hiç bakmıyordu. Artık durabileceği kadar uzaktan bakıyor ve gerekirse sert
  fren yapıyor. 40 otopilot sürüşünde (gündüz ve gece yağmur) karşıdan geçen trafiğin içine hızlı giriş 94'ten 50'ye
  indi; ortalama hız aynı (20 km/h), kaza ikisinde de 0. (Sayaç: `JBUSY=1`.) Aynı gün görülen ikinci kaza test
  düzeneğinindi: "dur" komutu arabayı sola dönmek için kavşakta beklerken tutmuş, ışık değişmişti; komut artık
  yalnızca açık yolda veriliyor.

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

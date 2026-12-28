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

Ölçüm (27 Aralık 2026, `plan_loop.sh` 9 tur; 16 test sürüşü × 5 dk, trafiği ve rotaları eğitimde yok; sürüşlerde
dakikada yaklaşık bir kez "dur" komutu verilir; göbek de modele bırakılır, ilk beş tur onu hiç görmemişken bile;
hepsi aynı son derlemeyle ölçüldü):

| Direksiyondaki | Müdahale başına metre | Müdahale |
|---|---|---|
| Model yok | 24 | 372 (9,1 km'de) |
| Tur 0 (yalnızca otopilotu izledi, 160 dk) | 352 | 63 (22,2 km'de) |
| Tur 1 (+ kendi sürdüğü 160 dk) | 401 | 56 (22,5 km'de) |
| Tur 2 | 610 | 37 (22,6 km'de) |
| Tur 3 | 769 | 30 (23,1 km'de) |
| Tur 4 | 836 | 28 (23,4 km'de) |
| Tur 5 (+ göbek, + dururken bulduğu anlar) | 1.525 | 15 (22,9 km'de) |
| Tur 6 | 900 | 26 (23,4 km'de) |
| Tur 7 (+ çizgiden geride durduğu anlar) | 1.554 | 15 (23,3 km'de) |
| **Tur 8** (seçilen model) | 1.264 | 18 (22,8 km'de) |
| Ağ yok: aynı girdilerle bir saatte elle yazılmış kural | 736 | 29 (21,3 km'de) |
| Otopilotun kendi cevabı (karşılaştırma; 15 ile 18 müdahale arası şans payı) | 1.515 | 15 (22,7 km'de) |

- **Sınav, tek başına** (güvenlik şoförü yok, 15 istasyonun hepsi modelde): 10 formun **10 tanesini geçti**,
  ortalama 99,8. Formlar (10–19) model geliştirilirken hiç kullanılmadı. Güvenlik şoförüyle ortalama 97,0: orada her
  müdahale −2 puandır.
- **Tek başına, ilk ciddi hataya kadar** (48 sürüş, 9401–9448): bu model için ölçülüyor. Önceki model eski derlemede ciddi
  hata başına 56,4 km sürmüştü (338 km'de 6 hata), otopilotun kendi cevabı 117,3 km (352 km'de 3 hata).
- **Hangi tur kalacak**: test sürüşlerine bakarak değil, bunun için ayrılan 32 sürüşte (9101–9132) seçildi: tur 5 1.063 m (42 müdahale), tur 7 1.031 m (43 müdahale), tur 8 1.176 m (39 müdahale).
  Farklar şans payının içinde: üç tur aynı sınıfta. `train/planner/chosen.txt` seçileni söyler.
- **En dürüst sayı** (hiç bakılmamış 32 sürüş, 9501–9532, güvenlik şoförüyle): müdahale başına **1.220 m** (37 müdahale, kaza 0); aynı sürüşlerde otopilotun kendi cevabı 1.644 m (27 müdahale). Bu küme artık kullanılmış sayılır.
- Güvenlik şoförüyle test sürüşlerinde kaza 0 (seçilen modelde). Öğrenme sürüşlerinde 320 km'de 7 kaza; o sürüşlerde
  araba bilerek itiliyor (aşağıda): ilk üç turun kazaları itme yumuşatılmadan öncesinden, 7. turunki de itmenin kendisinden
  (araba 2,4 m ötedeki park hâlindeki minibüse çevrilmiş); itme artık yalnızca araba durabilecekse yapılıyor.
- **Bulunan, henüz düzeltilmeyen eksik girdi**: "dönüş için hızlısın" yalnızca dönüşten önce hesaplanıyor; dönüşün içinde
  model hızının fazla olduğunu doğrudan görmüyor. Tur 7 tek başına bir sürüşte sola dönerken 7,4 m/s'ye çıktı (otopilot
  4 sn boyunca fren diyordu, dönüşün geçidinde yaya vardı), geniş açıldı ve direğe 10 km/h ile çarptı. Sıradaki iş.
- Kalan müdahalelerin çoğu geç fren (hareket eden öndeki araca çeyrek saniye geç), birkaçı şeritte 0,8 m kayma.

27 Aralık, ikinci tur (6–8. turlar arasında):

- **Sarıda karar değiştirme** düzeltildi (otopilot, trafik ve modelin girdisi birlikte): karar sarı yandığı anda verilir ve
  tutulur; durma eşiği sarının her saniyesi için 0,8 m/s² yükselir.
- **Dönüşte öndeki araç**: otopilot dönüşün içindeyken öndekine ancak merkezler 7,6 m'ye gelince fren yapıyordu, araç ne kadar
  uzun olursa olsun; göbekten çıkarken duran otobüse böyle çarpılmıştı (otopilotun saniyede 5 kez verilen cevabı). Artık
  dönüş yolu üzerindeki aracı düz yoldaki gibi izliyor. Eski kayıtların o türden satırları eğitime alınmıyor (`--old`).
- **Çizgiden geride durma**: modele, dönüşün başından ya da çizgiden biraz geride durmuş hâlde bulunduğu anlar da öğretiliyor
  (tek başınayken orada kalıp kalkmıyordu).
- **Kavşakta şerit değiştiren trafik**: sola dönecek bir araç çizgide şerit değiştirip dönüşünden vazgeçmiş ve sola dönen
  arabanın üstüne düz gelmişti. Hareket eden trafik artık kavşağa 24 m kala şerit değiştirmiyor (göbek hariç).
- **Göbekte "yol vermedi" sayımı**: göbekten çıkıp ilerideki geçitte duran aracın kuyruğu "yol verilmedi" sayılıyordu;
  otopilotun sınavı bu yüzden 30 formun 29'uydu, şimdi 30.
- Sürüşler arasında kalan durağan durum artık her simülasyonun başında temizleniyor; denenen sürüşler tek başına da, başka bir
  sürüşün ardından da aynı çıkıyor.

27 Aralık, üçüncü tur (tek başına ölçümün ciddi hatalarının izinden):

- **Görmediği yola "boş" demek**: 8. turun modeli tek başına 337 km'de 5 ciddi hata yaptı; 4'ü yan yoldan bir arabanın önüne
  çıkmaktı ve üçünde model otopilotun dediğini yapmıştı. Otopilot göremediği yolu ancak çizgide yürüme hızındayken arıyordu;
  YOL VER'e 4 m/s ile yuvarlanırken köşedeki büfenin ardındaki araba onun için yoktu. Artık yaklaşırken de arıyor: aynı 800
  geçişte 14 öne çıkma 0 oldu. Bedeli: o kör köşede neredeyse her seferinde durup bakıyor (ortalama bekleme 6,5 s yerine 8,0).
- **Kavşağın ortasında şerit değiştiren trafik**: dönüş noktasına yanaşan araba bir an 1 m/s'nin altına inince "duruyor"
  sayılıp şerit değiştiriyor, dönüşünü bırakıp önünden dönen arabanın üstüne geliyordu (otopilotun cevaplarının tek kazası).
  Artık 3 saniye gerçekten durmuş olmalı (kazayı bu önledi) ve önünden kimse dönmüyor olmalı (bu yalnızca önlem).
- **Dönüşte önündeki yayaya sürmek**: ne 80 sürüşlük regresyon, ne sınav, ne de 1.000 km'yi aşan tek başına sürüş gösterdi; bunun için
  yazılan deneme (`turns.sh`: dönüşün bittiği geçide konan yaya, her yöne 104 dönüş) ilk 12 vakada buldu. Otopilot
  dönüşte insanlara yalnızca eğri bitene kadar bakıyordu, geçit ise hemen sonrasında; ayrıca planladığı çizgiye bakıyordu,
  araba ise tam direksiyonda onun bir metre dışına taşıyor. Artık gövdesinin ve yayanın 1,5 saniye sonraki yerine, bir metre payla
  bakıyor. Zamanında çıkan 202, önüne atlayan 202 ve başka hız, iki yaya, ışıksız kavşakla 199 dönüşte değme yok (önüne
  atlayanlarda önce 2 m/s ile üç çarpma vardı; şimdi en yakını 0,57 m). Deneme regresyonda (tek değme kırmızı); sınavın 11.
  istasyonunda da araba dönmeye başlayınca biri adım atıyor.
- **Sahnelenmiş denemeler ve buldukları** (`staged.sh`, regresyonda): normal sürüşün göstermediği şey otopilotun önüne konuyor.
  Yandan kırmızıda geçen araç: otopilot bir aracı durduğu yerde görüyordu, birazdan olacağı yerde değil. 104 vakada 51
  çarpışma vardı; artık çarpışmayı önleyen en hafif freni seçiyor: 0. (66bd70e notundaki «9'dan 1'e» yanlıştı, eksik sayımdı: deneme,
  simülasyonun kendi değme sayacına bakmıyordu.) Çizgisinde duran zararsız araçta fren artmadı (11 ve 11). Öndekinin tam
  freni: 104'te 0 değme. Göbek çıkışında yaya: 208'de 0. Hedef: zamanında çıkana en az 1 m, geç çıkana değme 0.
- **Park etmiş araçların arasından koşan çocuk** (`dart.sh`): otopilot çocuğu, kediyi ve köpeği park etmiş arabaların üstünden,
  dönüşlerde ve kavşak ağzında yayaları duvarın ardından biliyordu; hepsi kaldırıldı. Daha önceki
  «insana değme 0» sonuçlarının bir kısmı bundandı. Park etmiş araçların yanından artık en çok 25 km/h ile geçiyor, oraya
  uzaktan ve yumuşak yavaşlayarak. **Bilinen sınır:** 104 vakanın 3'ünde değme, en hızlısı 2,8 m/s (10 km/h). Üçünde de tam
  fren çocuğun göründüğü karede; ilk görüldüğü uzaklık 3,4 / 3,5 / 3,8 m, hız 7,1-7,2 m/s, değme 0,58-0,88 s sonra.
- **Bilinen sınır, otobüsün arkasındaki araç**: araba onu otobüsün içinden görüyor (yayaları görmüyor). Gizleyince (`BUSHIDE=1`)
  durakta duran otobüs yan yoldan çıkanın görüşünü dakikalarca kapattı: 400 YOL VER geçişinin 77'si bir dakikada bitmedi
  (gizlemeyince 12). Çözüm yavaşça öne süzülüp bakmak; yapılana kadar kapalı.
- **Göbekten önceki kavşakta sola dönüş kayboluyordu**: "120 m içinde göbek var, sağ şeride" kuralı arabayı dönüşün
  şeridinden çıkarıyordu; navigasyon da orada rotayı kaybediyordu. 312 sola dönüşte 21 kayıp, şimdi 0.
- **Yan yoldan önümüze çıkan araç**: trafik, yeni kalkan arabayı o anki hızıyla uzakta sayıyordu (30 km/h ile çarpışma); artık
  hızlanacağını hesaba katıyor.
- **Emniyet sürücüsünün kendi son savunması**: otopilotun kurallarından bağımsız; 4 m/s² fren artık yetmiyorsa tam fren.
  Otopilot tek başına sürerken yalnızca sayıyor (kör an): 80 sürüşte 0. Bütün bunların bedeli ölçüldü: yol ve ortalama hız aynı.
- **Oyunda henüz denenmedi**: 27 Aralık'taki otopilot ve trafik değişiklikleri yalnız Unity'siz denemelerde görüldü. Unity
  açılınca bakılacaklar: yandan gelen araca fren (9 m/s²'ye kadar) doğal mı; dönüşte yayaya sert fren; park etmiş araçların
  yanından 25 km/h; YOL VER'de durup bakma; göbekten önce sola dönüşün şeridi; trafiğin kavşakta şerit değiştirmemesi;
  `I` ile modelin sürmesi.
- Güvenlik için ödenen: gündüz sürüşlerinde aynı sürede yaklaşık %3 daha az yol (50,9 yerine 49,4 km) ve o kavşakta bir
  dakikada geçemeyen 800'de 23 yerine 28. Regresyon bu oran %5'i geçerse ya da tek bir öne çıkma olursa kırmızı yanıyor.

27 Aralık, ilk tur (hepsi tek başına sürüşteki ya da sınavdaki hatadan geriye gidilerek bulundu):

- **Kendi süpürdüğü yol**: tek başına sürüşte kazaların sebebi, araba yolundan yana kaymışken (geniş biten dönüş,
  duran minibüsün çevresinden dolanma) önündeki duran aracın girdilerde olmamasıydı. Otopilot orada "gövdeni
  direksiyonun gösterdiği yay boyunca süpür, bir şeye değecekse dur" kuralıyla fren yapıyor; o kural artık dört girdi.
- **Sarı ışık** girdisi: "sarı: durmak için çok geç". Model eşiğin kıyısında önce fren yapıp sonra gaza basıyordu.
- **Seyrek durumlar öğretim kayıtlarına bilerek ekleniyor** (test sürüşlerine değil): öndeki aracın 7 m/s² ile durması,
  kırmızıda çizgiyi geçmiş durma, yönün 3–6° itilmesi, yanında duran bir araca doğru 7–10° itilmesi, arabanın hızının
  sıfırlanması. Model şeridin ortasından başka yer görmemişti, geri dönmeyi bilmiyordu.
- **Kalkmama**: model "duruyorum ve yakında yaya var" durumunu durmak için sebep sanıyordu. Hızın sıfırlandığı anlar
  kalkışı her türlü yerde gösteriyor.
- **Göbek** artık modelin işi. Siren hâlâ otopilotun (girdisi yok).

24 Aralık turunda düzeltilenler:

- **Kırmızıda geçme**: araba çizgiyi biraz geçmiş dururken model arkasında kalan ışığı görmüyordu; öndeki araç
  kalkınca o da kalkıyordu. Yeni girdi: "çizgiyi geçti, ışık yeşil değil".
- **Kalkmama**: kayıtlarda "duruyor ve bekliyor" satırı "duruyor ve kalkıyor" satırının 35 katıydı; kalkış satırları
  artık 6 kat ağırlıklı. Ayrıca kayıtların %11'i otopilotun kendi bölümlerindendi (DUR, göbek, siren) ve modele
  göremediği sebeplerle "dur" ya da "git" öğretiyordu; o satırlar artık eğitime girmiyor.
- **Dur komutu** ve **DUR / YOL VER levhası** artık modelin işi (girdileri var, kayıtlarda dur komutu veriliyor).
  DUR'da ne zaman çıkılacağına hâlâ simülasyon karar verir; model durmayı, saniyesini beklemeyi ve bakmak için öne
  çıkmayı öğrenir. Göbek ve siren hâlâ otopilotun.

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
- Otopilot 30 formda: 30/30 geçti, ortalama 99,8.
- Sınav otopilotta on bir gerçek hata buldu (dönüş öncesi sert fren, durağa hızlı yaklaşma, geçitte yeniden
  kalkış, göbekte yol vermeme, yol çalışmasında takılma...). Hepsi düzeltildi. Son ikisi: kalabalık göbekte 30 sn
  giremeyince sola dönüşten vazgeçip sağdan çıkıyordu; duran bir engelin arkasından çıkarken arkadan 40 km/s ile
  gelen arabanın önüne burnunu sokuyordu (artık duruştan şerit değiştirirken arkada 5 sn boşluk arıyor).

## 3. Sonraki büyük adımlar

- **Bilinen trafik kusuru**: ana yoldaki araçlar, kavşağın öbür yanındaki geçitte yaya varken kavşağın içinde
  duruyor ve DUR'lu yan yolu kapatıyor (bir sürüşte 103 sn). "Kendi çizgisinde beklesin" kuralı denendi: o sürüşü
  46 sn'ye indirdi ama başka kavşakları kötüleştirdi (en uzun duruş gündüz 67 → 81 sn, gece 45 → 122 sn), geri
  alındı. Kuyruğu görmek için: `QROAD` (tools/headless/README.md).
- **Sarı ışıkta karar değiştirme** (27 Aralık, düzeltildi): otopilot sarıda "3 m/s² ile durabiliyorsam dururum" kararını
  her adımda yeniden veriyordu; tam eşikte fren yaparken "geç"e dönüp çizgiye kırmızıda varıyordu. Karar artık sarı
  yandığı anda verilip tutuluyor (eşik sarının her saniyesi için 0,8 m/s² yükselir); trafik de aynı kuralda.
  Regresyon (80 sürüş, gündüz ve gece yağmur): kaza, temas ve kırmızıda geçme 0. En uzun duruş gündüz 40 sn (55 idi),
  gece yağmurda 61 sn (43 idi; bir motosikletin çapraz trafikte 51 sn boşluk beklediği bir kuyruk). Göbekte trafiğin
  kendi arasında 1 kutu çakışması görüldü; sebebi aranmadı.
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
  süren modelde eğitim 1001–1160 ve 2001–2740, test 9001–9016, sağlama ve tur seçimi 9101–9132 ve 9301–9348, bir kez bakılanlar 9201–9232, 9401–9448, 9501–9532);
  216–218 eğitim sırasında en iyi turu seçmek içindir, test değildir. Şehrin sokakları her sürüşte aynıdır.
- Kaza 0 hedefi model için değil, güvenlik şoförüyle birlikte sistemin tamamı için.
- Bu bilgisayarda aynı anda tek ağır iş: Unity kaydı ya da eğitim (bellek yetmiyor).

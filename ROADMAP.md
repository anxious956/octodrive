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
yüzden henüz hiç koşmadı**. O yüzden ikinci bir öğrenci var: resme değil arabanın **algıladığı 81 sayıya** bakar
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

**Buradaki sayılar eski şehirden (29 Aralık 2026).** Unity'siz deneme ortamı 21 Aralık'ta dışa aktarılmış şehri kullanıyordu: oyunda 366 park etmiş
araç varken orada 217. Gece ve yağmurda arabanın görüşü de kısalmıyordu, uzun sürüşler gece ile yağmuru hep birlikte
kullanıyordu (oyunda ikisi ayrı). Üçü de düzeltildi; şehir artık `tools/headless/city_*.txt` içinde ve şehrin kodu değişip dosyası
değişmezse testler kırmızı yanıyor. Bundan önceki bütün sayılar, otopilotun 370 km'de 0 hatası da, o eski ortamındır ve yenileriyle
karşılaştırılmaz. Unity ile aynı üç sürüş yapıldı (40'ar saniye, model sürerken): biri baştan sona aynı, ikisi 17–24 saniye aynı,
sonra küçük farklar (en çok 9 cm).

**15. tur (29 Aralık 2026): dört model ve dördünün ortak kararı (15p) ölçüldü, sınırların hepsini tutan yok, 13h kalıyor.** (`train/planner/round15.json`, `report.html`)
15p tek satırda takıldı: dönerken yandan kırmızıda geçen araç, 416'da 7 değme, 5 çarpma (sınır 6 ve 1; 13h 25 ve 11, otopilot 3 ve 0). Kazanç, dört modelde de aynı yönde: derste olmayan
hız ve zamanda yandan gelene değme 832'de 52'den 6–11'e, dönülen yoldaki kuyruğa değme 208'de 22'den 0'a. Aynı ders ve ayarla iki eğitim çok farklı çıkabiliyor (15a şerit sonunda 0 çarpma, 15b 15).
Hiç bakılmamış sürüşlere (11500–11547) ve yeni tohumlu sahnelere (CROSS 12104–12207, MERGE 8208–8415, dilim 62532–63363, DART 64000–64399, QUEUE 16208–16415, TAIL 17208–17415) dokunulmadı.
Birden çok modeli birlikte sürdürmek: `tools/plan_panel.py`, tek dosya (OPL2), araba cevapların ortancasını yapar; oyun da okur.

**14. tur (29 Aralık 2026): dört yeni modelin hiçbiri oyuna girmedi, 13h kalıyor.** Yazılı sınırların hepsini tutan olmadı (`train/planner/round14.json`, `report.html`): 14 karşıdan gelen
ve yaya birlikteyken araca değmede (22, sınır 5), 14b ve 14bh dönerken yandan gelene değmede (13 ve 14, sınır 6), 14h birleşmede takılmada (4, 13h 1). 13h de bu sınırları tutmuyor.
**13h'nin değmeler de sayılınca gerçek oranı**: tek başına, görülmemiş 48 sürüşte (11400–11447, yeni şehir) 280,6 km'de 6 ciddi hata; otopilot 302,4 km'de 1. Aşağıdaki
«kaza ve değme 0» sözlerinde araba ve otobüse değme ölçülmemişti.
Unity eşliği yeni kodla yeniden yapıldı: üç sürüşün ikisi baştan sona aynı, üçüncüsü 17 saniye aynı, sonra en çok 9 cm fark.

**Oyundaki model: tur 13h** (28 Aralık 2026; sayıların hepsi `train/planner/round13.json` ve `report.html`'de):

- **Tek başına, ilk ciddi hataya kadar** (48 sürüş, 9601–9648, bir kez bakıldı): 359,8 km'de 1 hata (önü boşken 20 sn durma), kaza ve değme 0.
  Tur 12: 348,5 km'de 2 hata (aynı tür). Otopilotun kendisi: 370,4 km'de 0. 1 ile 2 arasındaki fark bir şey kanıtlamaz.
- **Güvenlik şoförüyle, hiç bakılmamış 32 sürüş** (9701–9732): müdahale başına 1.319 m (32 müdahale), tur 12 1.122 m (36), otopilotun
  kendi cevabı 899 m (45); kaza 0 / 0 / 0. 16 test sürüşünde 15, tur 12 9 müdahale.
- **Normal sürüşte tur 12 ile aynı**: üç küme toplanınca (80 sürüş) tur 12 102 km'de 71 müdahale, 13h 105 km'de 68.
- **Sınav, tek başına** (form 20–29): 10'da 10, ortalama 99,8; güvenlik şoförüyle ortalama 94,7.
- **Asıl kazanç sahnelenmiş denemelerde** (tur 12 → 13h, 104'er vaka): yandan kırmızıda geçenle değme 44 → 0, öğretilmeyen türünde 28 → 5;
  sola dönerken karşıdan kırmızıda geçenle 46 → 14 (çarpma 22 → 1). Tur 12 karşıdan geleni girdi olarak almıyordu: farkın bir kısmı girdinindir.
- **Boşuna sert fren**: eski sayılar (16 → 19) sayacın hatasıydı; sayaç frenin sebebine karar verildikten sonra bakıyordu. Düzeltince
  9701–9732'de tur 12 ve 13h 0, otopilotun kendi cevabı 1.
- **Karar sıklığı** (28 Aralık): yukarıdaki sayılar saniyede 5 kararla. Oyunda artık saniyede 20, 1,5 m/s'nin altında 5 (`PlannerNet.Every`, `WALK`):
  durmaya yer varken çocuğa değme 272'de 4 → 273'te 0; güvenlik şoförüyle sınav 94,7 → 94,8, tek başına 10'da 10; 9701–9732'de müdahale 32 → 35 (şans payı içinde).
  Hiç bakılmamış 9901–9932'de 45,8 km'de 25 müdahale, kaza 0. Tek başına 48 uzun sürüşte ise 3 ciddi hata (2 çarpma, 1 kilitlenme; saniyede 5 kararla 1 idi, çarpma 0):
  şans mı, yeni sürüşlerde iki sıklık yan yana ölçülüyor.
- **Uzun sürüşlerin gösterdiği, sıradaki işler**: karşılıklı sola dönen iki araç arasında pay çok az (9612'de değdi, 9629'da burun buruna kaldı; model tek başınayken geri çekilmeyi bilmiyor);
  karşı yöndeki bir otobüs 8 m kala önüne kırıyor (9611).
  Her hızda 20 olunca geçide son santimlerde gaz-fren arasında gidip geliyordu (sınav 92,0). Denemelerde `PEVERY=12` eski hızdır.
  Kararsızlık bununla gizlendi, düzelmedi: 14. turun dersleri, durmanın son anını daha sık kaydeder.
- **Girdilerin hesabı** (29 Aralık): her cevapta yaklaşık 350 kişinin her biri için 50 noktada "görülüyor mu" diye bakılıyordu; önce uzaklığa bakılınca aynı girdiler
  (üç kayıt bayt bayt aynı) çok daha ucuza çıkıyor ve denemelerde bir adım yaklaşık 25 ms'den 1,5 ms'ye indi. Oyunda da aynı kod çalışır.
- **14. turun işleri**: duran aracın yanından geçerken direksiyonu az kırıp köşesine yavaşça değmek (208'de 2), ışıkta sola dönerken bekleme yerine kadar ilerlemeyip çizginin gerisinde kalmak (9627. sürüş),
  dönüşün içindeyken yandan gelen araç (ne otopilot ne model görüyor), siren.

Eski ölçüm, tur 0–8 (27 Aralık 2026, eski derleme ve kısa araba; `plan_loop.sh` 9 tur; 16 test sürüşü × 5 dk, trafiği ve rotaları eğitimde yok; sürüşlerde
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
| Tur 8 (13h'den önce oyundaki model) | 1.264 | 18 (22,8 km'de) |
| Ağ yok: aynı girdilerle bir saatte elle yazılmış kural | 736 | 29 (21,3 km'de) |
| Otopilotun kendi cevabı (karşılaştırma; 15 ile 18 müdahale arası şans payı) | 1.515 | 15 (22,7 km'de) |

- **Sınav, tek başına** (güvenlik şoförü yok, 15 istasyonun hepsi modelde): 10 formun **10 tanesini geçti**,
  ortalama 99,8. Formlar (10–19) model geliştirilirken hiç kullanılmadı. Güvenlik şoförüyle ortalama 97,0: orada her
  müdahale −2 puandır.
- **Tek başına, ilk ciddi hataya kadar** (48 sürüş, 9401–9448): bu model için ölçülüyor. Önceki model eski derlemede ciddi
  hata başına 56,4 km sürmüştü (338 km'de 6 hata), otopilotun kendi cevabı 117,3 km (352 km'de 3 hata).
- **Hangi tur kalacak**: test sürüşlerine bakarak değil, bunun için ayrılan 32 sürüşte (9101–9132) seçildi: tur 5 1.063 m (42 müdahale), tur 7 1.031 m (43 müdahale), tur 8 1.176 m (39 müdahale).
  Farklar şans payının içinde: üç tur aynı sınıfta. O zamanki seçim tur 8'di; bugünkünü `train/planner/chosen.txt` söyler.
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
  uzaktan ve yumuşak yavaşlayarak. Çocuk araba 4-20 m ötedeyken yola koşuyor; 400 vaka: durmaya yer olan 289'unda değme 0,
  durma yolundan yakında beliren 111'inde 9 değme, en hızlısı 3,6 m/s (13 km/h). Göründüğü karenin ardından tam fren
  başlıyor; fren basıncı bilerek 0,18 saniyede yükseliyor (`Ego.BRAKE_JERK`), yani 7 m/s'den durmak 3,2 m.
- **Arabanın gerçek boyu**: oyundaki E63 4,94 m, ama otopilot, denemeler ve model onu 4,50 m sanıyordu; oyunda önünde
  sandığından 22 cm az yer vardı. Artık her yerde 4,94 m. 27 Aralık 2026'dan önceki bütün ölçümler (80 sürüş, sınav, modelin
  müdahale başına metresi) kısa arabayla alındı.
- **Kilitlenmeler**: yol veren ile geçen aynı boşluğu farklı ölçünce ikisi de sonsuza kadar duruyordu (şerit sonunda 85 cm'e
  karşı 1 m; sola dönüşte kaba kutuya karşı gerçek eğri). Artık iki taraf aynı sayıyı kullanıyor. `locks.sh`: şerit sonunda 208
  (motosikletli ve motosikletsiz; 32'sinde motosiklet tam biz geçerken kalkıyor), karşıdan sola dönenle 104 vaka, hepsi geçti,
  değme 0. Regresyon, trafikte 90 saniye duran kuyruk başını da "LOCK" diye yazıyor. Geri çekilme kuralı, önü boşken
  başladığı anda bitiyormuş; düzeldi. Trafik ve otopilot değişti: önceki ölçümler eski trafikle alındı.
- **"Model sürüyor" ne demek**: gazı, freni ve direksiyonu model veriyor. Hangi şeritte gidileceğine ve dönüş yoluna rota kodu
  karar veriyor; geri çekilmeyi otopilot yapıyor ve bu müdahale sayılmıyor, artık ayrı yazılıyor. Eski sürüşlerdeki "önü
  boşken 20 sn durdu" hatalarının bir kısmı dünyanın kilidi olabilir; sayılamadı.
- **"80 sürüş" aslında 63'tü**: gece yağmur sürüşleri gündüzle aynı başlangıçları kullanıyordu ve 40'ın 17'si aynı sürüşün
  tekrarı çıktı. Gecenin artık kendi başlangıçları var (141–180); önceki "80 sürüş" sonuçları 63 farklı sürüş diye okunmalı.
- **Sağa dönen trafik boşuna bekliyordu**: YOL VER'den sağa dönen araçlar, yollarına çıkmayan karşı yöndeki araçları da
  bekliyordu; biri 106 saniye durup arkasına sekiz araç dizdi ve bir önceki kavşağı kapattı. Artık bizim araba gibi yalnız
  soldan gelene bakıyorlar. Yoğun ana yolda düz geçmek isteyen hâlâ uzun bekleyebiliyor (119 saniye görüldü).
- **Kaldırıma geri çıkmak**: yarım kalan şerit değişiminde eğik duran araba direksiyonu düz tutup 6 m geri gidiyor, kuyruğu
  kaldırıma taşıyordu (sahnelenmiş 105 vakanın 53'ünde, en çok 1,4 m). Artık geri giderken yola paralel hale geliyor: 0.
- **Yol çalışmasının yanında önüne kırmak** (sınavın 28. formu): arkadan gelen aracın hızını sabit sayıyordu, araç ise hızlanıyordu.
  Sahnelenmiş 420 vakada arkadakine 3 m/s²'den sert fren yaptırma 15'ten 0'a indi.
  Ayar bu vakalarda yapıldı; hiç kullanılmamış 420 vakada 10'dan 0'a. Ayrıca egonun arkasına kendisi giren araba: 350'de 3 (egonun
  suçu sayılmıyor). Arkadakinin 1,5 m/s² hızlanacağı sayılıyor; trafik yavaşken 2,2'ye kadar hızlanabiliyor (bilinen sınır).
- **Kaldırım ölçüsü**: her denemede, her adımda egonun dört köşesi kaldırıma ya da göbeğin adasına taşıyor mu diye bakılıyor;
  otopilotta 10 cm'den fazlası kırmızı. "Değme yok" bunu göstermiyordu.
- **Sınav kuralı sıkılaştı**: başka bir arabaya 3 m/s²'den sert fren yaptırmak artık bütün formlarda sınavı bıraktırıyor (eskiden
  4,5'ten sonra 3 puandı). Eski puanlar yeni kuralla karşılaştırılamaz. Suç, öbür arabanın hattına doğru kayanındır;
  hattından çekilene yazılmaz (16. form: yan yoldan dönen araba, egonun terk ettiği şeride arkasından girdi).
- **Yeni trafik, yeni yol değil**: 1840 sürüşten ikisi bile aynı değil, ama 9601–9648'in 48 sürüşünden 44'ü eğitimdeki bir
  sürüşün başladığı yerin 5 m yakınından başlıyor. Model bu tek şehirde ölçülüyor; görmediği bir yolda hiç denenmedi.
- **Sola dönerken kavşağın ortasında kalmak**: karşıdaki araba kırmızıda çizgisini biraz geçip durmuşsa ego onu geliyor sanıp
  bekliyor, yeşili olan öbür yol da egoyu bekliyordu. Sahnelenmiş 104 vakanın 93'ünde 26 sn; artık 0 (en çok 5,6 sn).
  O araba sonradan kalkarsa: dönüş başladıktan sonra ego karşıdan gelenin nerede olacağına hiç bakmıyordu (kırmızıda körlemesine
  fırlayana 26 vakanın 18'inde değdi); artık bakıyor, yeni 104 vakada 1 sıyırma, çarpma yok. Işığı yeşile dönende 0.
  Bu bakışın yan etkisi de bulundu: kendisi de sola dönecek arabanın önünde duruyor, ikisi 20 sn karşılıklı kalıyordu (104 vakanın
  34'ünde); sola sinyal veren artık sayılmıyor, 0.
  İkinci yan etki: "çarpışmamak için hızla çık" adımı geçitteki yaya için yapılan freni eziyordu, ego yayaya doğru 4 m/s'ye
  hızlandı (en az mesafe 5,0'dan 3,1 m'ye indi, değme yok). Yaya için fren varken artık hızlanmıyor; en az mesafe her koşuda ölçülüyor.
  Pedalı yukarı çeken tek karar buydu, ötekiler yalnız indiriyor. Artık yaya, hayvan ve hemen öndeki araba için fren istenen değer son
  sınır; hiçbir karar üstüne çıkamıyor. Yeni deneme (geçitte yaya + kırmızısında fırlayan araba, 104 vaka): sınır yokken 1 yayaya
  5,1 m/s ile çarptı, sınırla 0 ve en az mesafe 5,2 m. Bedeli: fırlayan arabayla 7 değme, 6'sı çarpma, en çok 1,8 m/s; suç kırmızıda
  geçende, önce yaya gelir. Karşıdaki yalnız fren lambasına değil, ölçülen yavaşlamasına da bakılarak "duruyor" sayılıyor.
  Düzeltme: dönüşte en sert fren 6 m/s², 9 değil (68e7f7e'nin notu yanlış; 9 yalnız düz yolda).
- **Modele dönüşte iki şey daha söyleniyor** (girdi sayısı 81 kaldı): sola dönerken karşıdan gelen, kırmızısında durması gereken de
  olsa (78-80), ve gövdesinin bir yayaya yaklaşması (38, 47). İlk kez 13. turun kayıtlarında var; eski kayıtlarda yoktu.
  Bilinen küçük eksik: park etmiş araçların ve duran otobüsün yanında otopilotun 35 cm yana açılması modele söylenmiyor.
  Sinyale güveniyor: trafikte sinyal her zaman gerçek niyet, yanlış sinyal veren araba simülasyonda yok (bilinen sınır).
- **Yeşilinde bekletilen trafik**: kilit, kendi yeşilinin 20 sn'sini boş yolda durarak geçirmek; 8-20 sn durup yürüyen "bekletildi". 80 sürüşte 4 araba bekletildi (eski
  sürümde 6), en uzunu 9,5 sn (10,5), hepsi sonra yürümüş. Sebep çoğunlukla karşılıklı iki sola dönüş ve ego'nun geri çekilip yol vermesi.
  20 saniyelik ölçüyle 80 sürüş yeniden koşuldu (28 Aralık, 100,4 km): kilit 0, kaza, değme ve kırmızı 0.
- **Son tam koşu**: 80 sürüş, 100 km, çarpma, değme, kırmızı yok; hazırlanmış denemelerde otopilot kimseye çarpmadı (kendi kırmızısında
  fırlayan ona değiyor; durmaya yetmeyecek yakınlıkta fırlayan çocukta 111'de 9). Sınav 30'da 30, geniş suçlamayla 29.
- **Göbekte üst üste binen trafik** (açık): 80 sürüşte 2 kez iki trafik aracı birbirine değiyor; eski sürümde de var, ego yok.
- **Bilinen sınır, görünüş**: araba arka dingili değil ortası etrafında dönüyor; dar dönüşte arkası dışa kayıyor gibi durabilir.
  Otopilot ve çarpışma aynı modeli kullandığı için kendi içinde tutarlı. Düzeltmek otopilotu değiştirir: 13. turdan sonra.
- **Bilinen sınır, otobüsün arkasındaki araç**: araba onu otobüsün içinden görüyor (yayaları görmüyor). Gizleyince (`BUSHIDE=1`)
  durakta duran otobüs yan yoldan çıkanın görüşünü dakikalarca kapattı: 400 YOL VER geçişinin 77'si bir dakikada bitmedi
  (gizlemeyince 12). Araba o vakalarda zaten ana yolun
  kenarına kadar süzülüyor; otobüs 30 m ötede durduğu için oradan da görüş açılmıyor. Şimdilik kapalı.
- **Göbekten önceki kavşakta sola dönüş kayboluyordu**: "120 m içinde göbek var, sağ şeride" kuralı arabayı dönüşün
  şeridinden çıkarıyordu; navigasyon da orada rotayı kaybediyordu. 312 sola dönüşte 21 kayıp, şimdi 0.
- **Yan yoldan önümüze çıkan araç**: trafik, yeni kalkan arabayı o anki hızıyla uzakta sayıyordu (30 km/h ile çarpışma); artık
  hızlanacağını hesaba katıyor.
- **Emniyet sürücüsünün kendi son savunması**: otopilotun kurallarından bağımsız; 4 m/s² fren artık yetmiyorsa tam fren.
  Otopilot tek başına sürerken yalnızca sayıyor (kör an): 80 sürüşte 0. Bütün bunların bedeli ölçüldü: yol ve ortalama hız aynı.
- **29 Aralık, 14. turdan önce değişen kurallar**: (1) yan yoldan çıkarken çizgiyi geçtikten sonra bir daha bakıyor; ana yoldan gelen 2,8 sn içinde
  orada olacaksa ana yolun kenarında bekliyor. En kötü durumda (gelen hiç fren yapmıyor) durmaya yer varken 535'te 0 değme, durmak için geçken 236'da 13
  değme, 6'sı çarpma. Normal YOL VER geçişlerinde bu kuralın çalıştığı hiç görülmedi. (2) Motosiklet de araba kadar uzaktan görülüyor (120 m; 60'tı):
  ölçüm bunu kanıtlamadı, yönü uyuyor. (3) Sarıda, kendi hızıyla kırmızıdan önce geçemeyecekse ve hâlâ durabiliyorsa duruyor; eskiden "geç kaldım" deyip gaz
  veriyordu. (4) Otobüs şerit değiştirirken burnunun önüne de bakıyor (ışıkta bize arkadan sürtüyordu).
  (5) Geri çıkarken burnu bir şeye sürtecekse önce düz geri gidiyor (durakta duran otobüse 15 cm'den değiyordu).
  Sarı için ayrı deneme var (`yellow.sh`, 208 vaka, çoğunda arkada araç): bilerek az fren yaptırılınca kırmızıda geçme 12'den 6'ya indi; otopilot ve 13h
  kendileri sürerken 0. Arkadan değen yok.
- **Regresyon, yeni şehir** (gündüz 40, gece 20, yağmur 20 sürüş, 98,9 km): kaza, değme, kırmızı 0; sınav 30'da 29. Bir araba ışıksız kavşakta 3 dakika
  yol bekledi (122). Eski ölçüte göre bu "kilit" sayılıyor ve kırmızı yanıyordu; ölçüt 29 Aralık'ta bu vaka görüldükten sonra değişti: birbirini tutan araçlar
  kilit, üstünden trafik akan kavşakta 3 dakika bekleyen ayrı sayılıyor (80 sürüşte 1'den çoksa kırmızı). Eski ölçüt önceki sürümde 0, bunda 1 kez yanıyor.
  15. turda: uzun bekleyen sağa dönsün.
- **Karar sıklığı oyunda da aynı**: oyun modele kare başına bir kez soruyordu (30 karede saniyede 15 cevap); artık simülasyonun saatine göre soruyor. Unity'de derlendiği
  henüz görülmedi, yalnız Unity'siz derlendi.
- **Bilinen sınır, görüş**: araba ve motosiklet her havada 120 m'den görülüyor. Test ortamında gece ve yağmurda oyundakinden çok yaya var.
- **Bilinen sınır, araya giren motosiklet** (açık): göbek kuyruğunda, arkada siren varken şeritlerin arasından geçen motosiklet bizim şeride kaydı, 10 km/h ile çarpıldı (11202). Trafiğin hatası; 15. turda.
- **15. turda yapılanlar** (2d86ec2 ve sonrası): kuyruğa çarpma (araba dönüşte gövdesinin gerçekten çizdiği yaya bakıyor: `QUEUETEST` 82'den 0'a), dönen uzun araç (dönmeden önce yanına
  bakıyor: `TAILTEST` 16'dan 0'a), vazgeçilen dönüş yaması (%21'den %13'e), iki tohumla eğitim, şerit sonu dersi. Görüntü: gündüz pozlaması ve kaldırım, uzak dağ, yeşil lamba, gece arkaya vuran far.
  Denenip geri alınan: pedalı yumuşatmak (fark yok, yol %3–7 kısa). Yeniden üretilemeyen: direğe giren kamera (10 dakikada en yakın direk 1,9 m).
- **16. tur listesi**:
  - Model, ilk iş: yandan kırmızıda geçen araç dönerken (`cross.sh`; dört eğitimin üçü ve 15p burada takıldı) ve durmaya yarım metreden az yer varken koşan çocuk (13h 15'te 3, otopilot 13'te 0).
    Önce sebep: 15p'nin çarptığı vakalarda otopilotun cevabı ile modelinki yan yana.
    Sonra girdi mi, öğrenme mi: yalnız CROSS satırlarında küçük bir ağ, ayrılmış satırlarda ölçülür. Orada da öğrenemiyorsa bilgi 81 sayıda yok, ders değil girdi eklenir.
  - Baştan yazılacak: kaç tohum, tek model mi panel mi, seçim kuralı. Sonuç görüldükten sonra birleştirme yok.
  - Kaldırım: (227, 217) ve (227, 228) köşelerinde sola dönerken gövdenin köşesi kaldırımın üstüne çıkıyor; otopilot da (32 sürüşte 4 kez, en çok 15 cm). Önce dönüşün çizgisi, sonra sınır (10 cm üstü 0).
  - Şerit sonunda motosikletlerin arasında bekleyip kalma (15p 208'de 3).
  - Sınırlar: her satırda paylı, seçim yeni tohumlarda; sınır yazılmadan önce her sütun 13h ve otopilotla bir kez okunacak (bu turda (p) kuralı 13h'yi de eliyordu, sonra fark edildi).
  - Aşağıdaki listeden kalanlar: uzun beklemede sağa dönmek, göbekte üst üste binen araçlar, güvenlik şoförünün payını yolla ölçmek, ışınlanmayı kaldırmak, tek tip araba gövdesi (indirme için kullanıcının onayı).
  - Görüntü: direk arabayla kameranın arasına girip görüntüyü bölüyor (kamera direğe değmiyor): araya giren saydamlaşsın ya da kamera dönüşün içine kaysın. Dağ düz tek renk: aşağısı sise karışsın, kenarı yumuşasın.
- **15. tur listesi** (14. turun kaydı 29 Aralık'ta d61c793 ile başladı; otopilot o noktada donduruldu):
  - Gaz–fren kıpırtısı (3 m/s üstünde, 4 sn içinde iki kez yön değiştiren ivme; `JOLTS` satırı): aynı 15 sürüşte otopilot km'de 4,1, 13h 5,2.
    Çoğu öğretmenin kendisinden geliyor: önce otopilotun pedalı yumuşatılacak. Bir kısmı trafikte olağandır, sıfır beklenmez.
  - Dönen uzun araç: 11235'te iki araç yan yana dönmeye başlarken sağ şeritteki ambulans ya da itfaiye sağa döndü, 13h yanından geçerken 8 km/h ile çarptı. Otopilotun cevabı
    da son ana kadar aynıydı (-1,3), sonra -9. Olası neden: dönen uzun aracın arkası bizim şeride savruluyor, hesaba katılmıyor; daha kanıtlanmadı.
  - Görsel (yorumcu, ilk oyun içi sürüş: gündüz 6, gece 7, yağmur 8), sırasıyla: gündüz pozlaması (kaldırım ve beyaz arabalar patlıyor), koyu dağ, tek tip araba gövdesi,
    ego'nun tavanı ve camı, gece arkasına vuran çok güçlü ışık, dönüşte direğe giren kamera.
  - Şehrin dışına çıkıp ışınlanma: 80 sürüşte 86 kez oluyordu (oyunda da). Dönüşten vazgeçen araba son kavşakta düz gidip şehirden çıkıyordu; artık
    öteki dönüşü alıyor (aynı 16 sürüşte 17'den 4'e). Kalanı: köşede yanlış şeritte kalmak, yeşilde kaçırılan dönüş (107). Kalıcı çözüm: yolların sonunda
    geri dönüş yeri. Işınlanma hâlâ ışığın rengine ve arkadan gelenin hızına bakmıyor.
  - Vazgeçilen dönüş (rota kodunun kusuru, modelin değil): 16 sürüşte planlanan 120 dönüşün 25'i (%21) yapılamıyordu; 11'inde yan şerit doluydu, 11'inde
    araba çizgiye 28 m kala vazgeçiyordu. Yama hazır, denendi (`data/planner/session_2026-12-28/r15_turns.patch`): 113'te 12 (%11), kaza yok. Kalanı: dolu
    şeritte yavaşlayıp arkadaki boşluğa girmek. Sayaç: her sürüşün GAVEUP satırı.
  - Trafik: ışıksız kavşakta uzun bekleyen sağa dönsün (122). (Düzeltildi: siren varken ve kuyrukta motosiklet yanındaki arabaya kaymıyor; 11202, 11220, 11230.)
    göbekte üst üste binen araçlar; dönüş sonunda gerçek dışı sert fren.
  - Otopilot: gece ve yağmurda araba menzili kısalmıyor (kısalınca bir DUR vakası çarpıyor); yanımızla aynı hizadaki araca şerit değiştirme; göbek (11223).
  - Model, ilk iş: yandan kırmızıda geçen araca derste olmayan hız ve zamanlarda değme. Aynı 1664 vakada otopilot 3, 13h 87, 14h 92 değme; otopilotun cevapları
    modelin sıklığında 832'de 0. Öğretilen hız ve zamanlarda model otopilot kadar sert frenliyor (ayrılmış 133 satırda
    ikisi de 9 m/s²), öğretilmeyenlerde satırların onda birinde 2 m/s²'den fazla yumuşak, otopilotun geçtiği yerde beşte birinde fazla sert. Yani eksik olan
    ders çeşidi. Değmeyi hangisinin yaptığı ayrılmadı. Bu türden ders kaydedilecek, ölçmek için yeni bir tür gerekecek.
  - Güvenlik şoförü otopilotun kendi cevaplarından da direksiyonu alıyor: 36 km'de 16 kez, 11'i "şeridinden çıkıyor". Hepsi dönüşün bittiği
    adımda ya da tam 3 s sonra: kuralın payı süreyle ölçülüyor, dönüşten yürüme hızında çıkan araba 3 s'de düzelmiş olmuyor. Pay, gidilen yolla ölçülecek. O zamana kadar
    müdahale sayısı bu tabanla yan yana yazılır.
  - Otopilot, ilk iş: sağa dönerken dönülen yolda duran kuyruğun son arabasına geç fren. Görülmemiş 48 sürüşteki iki çarpma da bu: otopilotun kendisi (11432, 2,3 m/s) ve
    onun aynı cevabını veren 13h (11427, 3,0 m/s). 5 m kalana kadar frene basmıyor.
  - Model: duran aracın ya da yol çalışmasının yanından geçerken köşesine 0,5-1 m/s ile sürtme (11405, 11413, 11444). CRASH satırına çarpmadan önceki hız yazılacak.
  - Ölçme, ilk iş: aynı ayarla iki ayrı tohumdan eğitilmiş iki model arasındaki fark. 14. turda aynı ek ders müdahaleyi bir çiftte 34'ten 23'e indirdi, öbüründe 35'ten 38'e
    çıkardı: tek eğitimden gelen on müdahalelik fark model farkı diye okunamaz. Ayrılmış satırlarda ortalamanın yanına en kötü %1 de yazılacak.
  - Model: şerit değiştirmenin sonunda direksiyonu geri çevirmeyi seyrek kaçırıyor (14h); OVERRUN sayacı yakalıyor.
  - Model: sürdüğü sıklıkta öğrenmesi; PASSTEST'teki köşe değmeleri; 9627; tek başınayken geri çıkamaması; sınav formları 7 ve 11.
  - Ölçüm: tezgâh ile oyunun alan alan dökümü; uzun sürüş eşliği; oyunun kendi Update döngüsüyle eşlik (değişken kare süresi).
- **Oyunda henüz denenmedi**: 27 Aralık'taki otopilot ve trafik değişiklikleri yalnız Unity'siz denemelerde görüldü. Unity
  açılınca bakılacaklar: yandan gelen araca fren (9 m/s²'ye kadar) doğal mı; dönüşte yayaya sert fren; park etmiş araçların
  yanından 25 km/h; YOL VER'de durup bakma; göbekten önce sola dönüşün şeridi; trafiğin kavşakta şerit değiştirmemesi;
  `I` ile modelin sürmesi; E63'ün gövdesi 4,94 m'lik çarpışma kutusundan önde ya da arkada taşıyor mu; dönüşte arkanın
  savrulması nasıl görünüyor.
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
  süren modelde eğitim 1001–1280, 2001–3280 ve sahnelenmiş 20000–44759, test 9001–9016, tur seçimi 9101–9132, 9301–9348 ve 9801–9832, bir kez bakılanlar 9201–9232, 9401–9448, 9501–9532, 9601–9648, 9701–9732);
  216–218 eğitim sırasında en iyi turu seçmek içindir, test değildir. Şehrin sokakları her sürüşte aynıdır.
- Kaza 0 hedefi model için değil, güvenlik şoförüyle birlikte sistemin tamamı için.
- Bu bilgisayarda aynı anda tek ağır iş: Unity kaydı ya da eğitim (bellek yetmiyor).

# Unity'siz test düzeneği

Simülasyonun çekirdeği (`SimCore.cs`, `Perception.cs`, `Exam.cs`) Unity olmadan, konsol programı olarak derlenir
ve şehirde saatlerce sürüş birkaç dakikada denenir. Unity açık olsa da çalışır, belleği yormaz.

```bash
cd tools/headless
dotnet build -c Release -o out1 && dotnet build-server shutdown
./full_fast.sh out1                 # full.sh ile aynı sürüşler ve testler, parçaları yan yana
./staged.sh out1 auto               # yandan kırmızıda geçen araç, öndekinin tam freni, göbek çıkışında yaya (yaklaşık bir dakika)
./dart.sh out1 auto                 # park etmiş araçların arasından koşan çocuk (PARKV=<m/s>: yanlarından en çok bu hızla)
./turns.sh out1 auto                # dönüşün bittiği geçitte yaya: zamanında / önüne atlayan / öğretilmemiş koşullar (auto | echo | model <ağırlık>)
./locks.sh out1                     # birbirini sonsuza kadar bekleyen iki araç: şerit sonu (MERGETEST=52,8000), karşıdan sola dönen
                                    # (OPPTEST=52,8500) ve geri çekilirken arkada biri (OPPBACK=1 OPPTEST=...). Modelle de: ./locks.sh out1 model w.bytes
                                    # TDBG=1: tek vakanın saniye saniye izi, TDBG=1 MERGETEST=1,8073 ./out1/h.exe
PASSTEST=26,8700 ./out1/h.exe       # yol çalışmasının yanından geçerken arkadan gelen araçlar (staged.sh'nin içinde)
ANGLETEST=26,9400 ./out1/h.exe      # şerit değişiminin ortasında eğik kalıp geri çekilmek (locks.sh'nin içinde)
HASHSECS=0 HASHTEST=101-140 ./out1/h.exe   # iki sürüş aynı mı: her tohumun başlangıcı tek sayı olarak
ECUT=old EXAM=1 ./out1/h.exe        # sınavı eski puanlamayla (4,5 m/s², 3 puan) değerlendir
./kerbs.sh ad dosyalar...           # KERB satırlarının toplamı: gövde kaldırıma taştı mı (bütün betikler kendisi yazıyor)
OVERGO=1 OVERTEST=26,10600 ./out1/h.exe   # aynısı, ama karşıdaki sonradan kalkıyor (yeşilde ya da kırmızıyı bitirerek)
OVERLEFT=1 OVERTEST=26,10900 ./out1/h.exe # karşıdan gelen de sola dönecek: karşılıklı beklememeleri gerek
OVERMAN=1 OVERGO=1 OVERTEST=26,11000 ./out1/h.exe # karşıdaki kırmızısında fırlıyor, dönüşün bittiği geçitte de biri yürüyor (yayaya değmek kırmızı)
OVERTOLD=1                          # OVERTEST ve TURNTEST ile: otopilotun fren yaptığı şey modelin girdilerinde de var mı, kaç an
OVERTEST=26,9600 ./out1/h.exe       # sola dönmek için kavşakta beklerken karşıdaki çizgisini geçip durmuş (locks.sh'nin içinde)
./yield.sh out1                     # YOL VER kavşağından 400 geçiş; YIELDLOG=dosya: bir dakikada geçemeyenleri ne tuttu
DURTEST=1 YIELDRUNS=50,100 ./out1/h.exe 1 1   # yalnız YOL VER kavşağı: her yönden 50 geçiş, tohum 100'den
./full.sh out1                      # tam regresyon -> final1.txt (40 gündüz + 40 gece-yağmur sürüş, hayvan,
                                    # otobüs, DUR, ambulans, nezaket, göbek testleri)
EXAM=30 ./out1/h.exe                # ehliyet sınavı, 30 form, otopilot
EXAM=1 EFORM=0 ESTATION=14 ./out1/h.exe   # tek istasyon, iz dökümüyle (EFINE=1: 0,1 sn adım)
MANUALTEST=1 ./out1/h.exe           # direksiyonda "insan" (betik): dikkatli / gaza basan / dönmeyen
GUARDTEST=1 ./out1/h.exe            # güvenlik şoförü ölçüsü: sahte modellerle müdahale başına metre
./exams.sh out1                     # sınavın kendi denetimleri, hepsi: exam1.txt, manual1.txt, bad1.txt, guard1.txt, standin1.txt
BADTEST=1 ./out1/h.exe              # kötü sürücüler sınavda: beşi de KALMALI (biri geçerse puanlama hatalı)
EMODEL=echo EXAM=3 ./out1/h.exe     # sahte model sınavda (echo | straight | nobrake; EALONE=1: güvenlik şoförsüz)
ROUNDTEST=1 ./out1/h.exe 1 1        # göbek (NIGHT=1 ile gece)
TRACE=143 ./out1/h.exe 5 104        # 104 numaralı sürüşün 143. saniyesinden iz
QROAD="EW 4 -1 215 262" QT=296 ./out1/h.exe 7 122   # bir yolun kuyruğu, 60 sn boyunca (QEVERY=1: her saniye) ve
                                    # yan yol çizgisindeki öndeki aracı kimin tuttuğu
```

## Sayılardan süren model (planner)

`Planner.cs`'teki model kamera resmi yerine arabanın algıladığı 74 sayıyı alır; bu yüzden öğrenme döngüsünün
tamamı burada, Unity'siz çalışır (5 tur yaklaşık bir saat, numpy yeter):

```bash
./plan_loop.sh out1 5               # kayıt -> eğitim -> 16 test sürüşü -> kendi sürerken kayıt (DAgger) -> ... -> sınav
                                    # sonuç: train/planner/curve.txt, planner.bytes (Play'de I tuşu için Resources'a da kopyalanır)
python ../plan_report.py            # train/planner/report.html
./plan_loop.sh out1 7 5             # 5. turdan devam: elde olan satırlar ve eğrinin üstüne iki tur daha (araya
                                    # ./plan_record.sh out1 r1 1041 8 5 4 ile otopilotun yeni bir kaydı da konabilir)
./plan_try.sh out1 ../../train/planner/planner.bytes    # tek modeli 16 test sürüşünde dene: müdahale başına metre,
                                    # sebepler, ve model fren yapmadığında otopilot NEYE fren yapıyordu
./plan_try.sh out1 w.bytes v5 9101 4    # aynısı, modeller arasında seçim için ayrılmış 32 sürüşte (9501 4: seçilen modelin
                                    # en sonda bir kez ölçüldüğü 32 sürüş; kullanıldı, 9201 de öyle; sıradaki için 9701 4). Hangi turun modeli kalacaksa train/planner/chosen.txt'e yazılır.
./plan_retest.sh out1 5             # 0-4. turların test sürüşlerini bu derlemeyle yeniden sür (simülasyon ya da modele
                                    # bırakılan bölümler değiştiyse eğri tek ölçüyle kalsın)
./plan_refs.sh out1                 # karşılaştırma satırları: otopilotun kendi cevabı, elle kural, model yok
./plan_first.sh out1 w.bytes first 30 9601   # 48 sürüş, güvenlik şoförü yok, her biri ilk ciddi hataya kadar. w.bytes yerine
                                    # echo: otopilotun cevabı saniyede 5 kez; auto: otopilotun kendisi. Bir tohum kümesi tek
                                    # bakışlıktır: 9301 ve 9401 kullanıldı (9301 artık turlar arasında seçim için).
PLAN=record POUT=x.bin ./out1/h.exe 4 1001,1002     # otopilot sürer, saniyede 5 satır (74 girdi + direksiyon, pedal, kim sürdü:
                                    # 0 otopilot, 1 model, 2 müdahale sırasında, 3 otopilotun kendi bölümü (siren): eğitime girmez)
PLAN=drive PNET=w.bytes PDBG=1 ./out1/h.exe 5 9001  # model sürer; her müdahalede gördükleri ve sebebi
PLAN=drive PNET=w.bytes PTRACE=25.7 ./out1/h.exe 1 9003   # o saniyeden önceki 5 sn: model, otopilot, dinlenme
                                    # değerinde olmayan bütün girdiler, ve otopilotun hangi araca fren yaptığı (o araç
                                    # olmasa yapmayacağı). Saat simülasyonun saatidir: FIRST'ün saniyesinden 5 sn ileride.
                                    # PNEAR=20 eklenirse her satırın altında arabanın haritadaki yeri, yönü, dönüş planı ve
                                    # 20 m içindeki her aracın yeri, yolu, planladığı dönüş ("left" artı ise solda).
PLAN=drive PNET=w.bytes POUT=x.bin PTRACE=187 PNEAR=14 ./out1/h.exe 4 2706   # KAYIT sürüşündeki (d<tur>_*.log) bir kazayı
                                    # yeniden görmek için POUT şart: öğretme olayları (itme, durdurma, kısa durdurma, öndekinin
                                    # ani freni) yalnızca kayıtta olur, POUT'suz aynı tohum başka bir sürüştür.
PLAN=drive PNET=w.bytes PALONEAT=274.2 ./out1/h.exe 5 9501   # güvenlik şoförü o saniyeye kadar var, sonra yok: 5 sn içinde
                                    # araçlara kalan en az yer ve değme ("SOLO"). Bir müdahale gerçekten gerekli miydi?
                                    # (Model sürerken her koşunun sonunda "TURNS": sol ve sağ dönüşler, geçidinde biri varken hız ve değme.)
PLAN=drive PALONE=1 PFIRST=1 PNET=w.bytes PWHERE=607 ./out1/h.exe 11 9325   # o saniyeden 1,2 sn öncesinden başlayarak her
                                    # adımda araba nerede, sıradaki çizgi kaç metre ileride ve ışığı ne (kırmızı ışık hatasının izi)
PLAN=drive PALONE=1 PNET=w.bytes ./out1/h.exe 5 9001    # güvenlik şoförü hiç yok: kaza sayısına bakılır
PLAN=drive PALONE=1 PFIRST=1 PNET=w.bytes ./out1/h.exe 30 9001   # her sürüş ilk ciddi hatada biter (kaza, kırmızı, insana
                                    # değme, öne çıkma, DUR'u geçme, önü boşken 20 sn durma; ve sınavın öbür ağır hataları:
                                    # göbekte yol vermeme, ambulansı tutma, yoldaki insana 0,5 m'den yakın geçme, sınırı 1 sn
                                    # 15 km/s aşma, 1 sn ters şerit, dur denince 8 sn'de durmama): "FIRST tohum metre saniye bölüm hata"
PLAN=record PFIRST=1 ./out1/h.exe 30 9001   # aynı ölçü, direksiyonda otopilotun kendisi (her adımda cevap verir; echo ve model saniyede 5)
PLAN=echo ./out1/h.exe 5 9001       # model yerine otopilotun kendi cevabı (bu ölçünün tavanı); PLAN=none: model yok
PLAN=formula ./out1/h.exe 5 9001    # ağ yok: aynı girdilerle elle yazılmış kural (girdilerin tek başına değeri)
PLAN=record PWHY=1 ./out1/h.exe 8 1003     # otopilot dururken girdilerin hiçbiri "dur" demiyorsa say ve göster (eksik girdi avı)
EDBG=1 EMODEL=planner EALONE=1 PNET=w.bytes EXAM=3 EFORM=2 ESTATION=8 ./out1/h.exe   # sınavda saniyede bir: model ne görüyor, ne diyor
EMODEL=planner PNET=w.bytes EXAM=3 ./out1/h.exe     # model ehliyet sınavında (EALONE=1: güvenlik şoförsüz)
PEVERY=12 ...    # her denemede: modelin iki cevabı arasındaki adım (varsayılan 3 = saniyede 20, 1,5 m/s altında hep 5; 28 Aralık 2026'dan önceki sayılar 12 ile)
COSTTEST=w.bytes ./out1/h.exe    # bir cevabın süresi: girdiler, ağ, yanında simülasyonun bir adımı
PWALK=0 ...       # yavaşken de aynı sıklık (varsayılan 1.5: bu hızın altında, m/s, saniyede 5 cevap)
GLOOK=12 ...      # sınavda güvenlik şoförü modele her kaç adımda bir bakar (seyrek ve sık soran iki model aynı gözle ölçülsün diye)
PEMPTY=1 PLAN=drive ...    # "boşuna fren" sayacının kendi denemesi: araya sebepsiz frenler konur, kaçının sayıldığı yazılır
WAYTEST=9101,9102 ./out1/h.exe    # panelde çizilen yol, sonradan gidilen yolla karşılaştırılır (TDBG=1: tek tek)
./cross.sh out1 auto    # dönüşün içindeyken yandan kırmızıda geçen araç, bir de çizgisinde duran (CROSSOFF=1: ona bakmayan eski otopilot)
./edge.sh out1 auto     # yan yoldan çıkarken, çizgiyi geçtikten sonra görünen hızlı araç; hiç fren yapmaz (LOOKOFF=1: bir daha bakmayan eski otopilot, EDGEWAIT=1: bekleyen sonra çıkıyor mu)
./yellow.sh out1 auto   # önünde ışık sarıya dönüyor, arkasında araba ya da otobüs; weak: ilk 1-2,4 sn az fren (REDOFF=1: geç sarıda gaz veren eski otopilot)
PARITY=1 ./out1/h.exe    # Unity'deki Capture.Parity ile aynı üç sürüş; karşılaştırma: python parity.py <bu çıktı> ../../unity/Captures/parity_unity.txt
FILM=1 PEVERY=3 PNET=<ağırlıklar> ./out1/h.exe    # Unity'deki Video.ModelDrive'ın filme aldığı sürüş, resimsiz: hız ve burnun dur çizgisine uzaklığı
# Tek başına sürüşlerin sonunda (PFIRST=1): OVERRUNS şeritten taşma, JOLTS gaz–fren kıpırtısı (3 m/s üstü; walking: altı). LANEWHY=1 taşmanın yerini yazar.
EXAM=30 EFORM=16 ESTATION=5 ENEAR=30 ./out1/h.exe   # sınavın bir istasyonunda arabanın 30 m çevresindeki araçlar (burada "left" artı ise SAĞDA)
python ../../train/train_planner.py --data "d/r*.bin" "d/d*.bin" --old "d/r[0-2]_*.bin" --out w.bytes   # --old: otopilotun
                                    # cevabı sonradan değişen anlar (dönüşte, 28 m içinde araç varken) eski kayıtlardan çıkarılır
```

Şehir: `city_*.txt`, Unity'den `Capture.ExportCity` ile. `CityBuilder.cs` değişip dosyalar değişmezse testler kırmızı yanar. SimCore'daki `World` sabitleri
(yol yeri, genişlik) değişirse yanmaz: onu yalnız `PARITY` yakalar.

Kayıtta ve test sürüşlerinde dakikada yaklaşık bir kez "dur" komutu verilir (hız 18 km/s üstündeyken, yalnızca açık
yolda; durduktan 2 sn sonra bırakılır): model dur komutunu böyle öğrenir ve böyle sınanır.

Öğretim kayıtlarına (test sürüşlerine değil) seyrek olan durumlar bilerek eklenir, yoksa model onları hiç görmez:
öndeki aracın 7 m/s² ile durması, arabanın kırmızıda çizgiyi 0,4–1,1 m geçmiş durması, yönünün 3–6° itilmesi
(12–25 sn'de bir), ileride yanında duran bir araca doğru 7–10° itilmesi, ve hızının sıfırlanması (16–28 sn'de bir,
yakında yaya varsa daha sık: kalkışı her türlü yerde görsün diye). Her kaydın sonunda `EVENTS` satırı kaçar kez
olduğunu yazar. Öğrenme sürüşlerindeki kazaların çoğu bu itmelerdendir; modelin ölçüsü test sürüşleridir.

Her sürüşün çıktısında ayrıca: `STOOD` (30 sn'den uzun duruş: nerede, önünde ne var; `STOODWHY=1` sebebini de arar), `LOCK` (trafikte
kuyruğun başında, ışıklı kavşakta önü ve yaya geçidi boşken kendi yeşilinin 20 sn'sini, ışıksızda 90 sn'yi durarak geçiren araç), `BACKED` (geri çekilme), `LINE` (çizgiye kalan mesafe),
`EMPTYBRAKE` (girdilerde sebep yokken fren), `HELPS` (model sürerken otopilotun yaptığı, müdahale sayılmayan geri çekilmeler).

Dizüstünde: ağır yükte şarj yetişmiyorsa `echo 4 > .pjobs` aynı anda koşan sürüş sayısını düşürür (koşarken de
değiştirilebilir; dosya yoksa 8). `JBUSY=1`: trafiğin boşalmamış kavşağa kaç kez girdiğini yazar.

`compile/c2.csproj`: Unity tarafındaki **bütün** kodun (Scripts + Editor) derlenip derlenmediğini Unity'yi
açmadan sınar: `cd compile && dotnet build -c Release`. (Unity'nin `Library/ScriptAssemblies` klasörü dolu olmalı:
proje en az bir kez Unity'de açılmış olmalı.)

Unity başka yerde kuruluysa: `dotnet build -p:UnityManaged="...\\Editor\\Data\\Managed\\UnityEngine"`.

- `beside.sh <build> <auto|echo|model> [weights]`: `QUEUETEST` (a queue standing in the other lane of the road turned into) and `TAILTEST` (a long
  vehicle turning right beside the car). `SWEEPTURN=0`, `TAILLOOK=0`: as it was before either was looked at.
- `jolts.sh <build> [weights]`: gas and brake by turns, a kilometre; `JWHY=1` with `KEEP=<file>`: what was asked of the pedal before each.
- `SIDETEST` with `SWIDER=lesson` (any speed and timing but a slice kept out of the lessons) or `SWIDER=slice` (only that slice, to measure).
- `MERGETEST` with `TREC=<file>` records lessons at the lane's end (pushed 3 to 7 degrees off its line now and then).
- `python tools/plan_panel.py out.bytes a.bytes b.bytes ...`: several models in one file; the car does the middle of their answers.
- `jolts.sh` also prints how often the car left its lane at speed (OVERRUN) and how many planned turns were given up.
- Unity `Video.ModelDrive` with `DRIVEFRAMES=123,464`: the same drive, only these pictures (Captures/drive_try), for trying a light.

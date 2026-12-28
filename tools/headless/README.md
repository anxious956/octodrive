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
EXAM=30 EFORM=16 ESTATION=5 ENEAR=30 ./out1/h.exe   # sınavın bir istasyonunda arabanın 30 m çevresindeki araçlar (burada "left" artı ise SAĞDA)
python ../../train/train_planner.py --data "d/r*.bin" "d/d*.bin" --old "d/r[0-2]_*.bin" --out w.bytes   # --old: otopilotun
                                    # cevabı sonradan değişen anlar (dönüşte, 28 m içinde araç varken) eski kayıtlardan çıkarılır
```

Kayıtta ve test sürüşlerinde dakikada yaklaşık bir kez "dur" komutu verilir (hız 18 km/s üstündeyken, yalnızca açık
yolda; durduktan 2 sn sonra bırakılır): model dur komutunu böyle öğrenir ve böyle sınanır.

Öğretim kayıtlarına (test sürüşlerine değil) seyrek olan durumlar bilerek eklenir, yoksa model onları hiç görmez:
öndeki aracın 7 m/s² ile durması, arabanın kırmızıda çizgiyi 0,4–1,1 m geçmiş durması, yönünün 3–6° itilmesi
(12–25 sn'de bir), ileride yanında duran bir araca doğru 7–10° itilmesi, ve hızının sıfırlanması (16–28 sn'de bir,
yakında yaya varsa daha sık: kalkışı her türlü yerde görsün diye). Her kaydın sonunda `EVENTS` satırı kaçar kez
olduğunu yazar. Öğrenme sürüşlerindeki kazaların çoğu bu itmelerdendir; modelin ölçüsü test sürüşleridir.

Dizüstünde: ağır yükte şarj yetişmiyorsa `echo 4 > .pjobs` aynı anda koşan sürüş sayısını düşürür (koşarken de
değiştirilebilir; dosya yoksa 8). `JBUSY=1`: trafiğin boşalmamış kavşağa kaç kez girdiğini yazar.

`compile/c2.csproj`: Unity tarafındaki **bütün** kodun (Scripts + Editor) derlenip derlenmediğini Unity'yi
açmadan sınar: `cd compile && dotnet build -c Release`. (Unity'nin `Library/ScriptAssemblies` klasörü dolu olmalı:
proje en az bir kez Unity'de açılmış olmalı.)

Unity başka yerde kuruluysa: `dotnet build -p:UnityManaged="...\\Editor\\Data\\Managed\\UnityEngine"`.

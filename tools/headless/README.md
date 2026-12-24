# Unity'siz test düzeneği

Simülasyonun çekirdeği (`SimCore.cs`, `Perception.cs`, `Exam.cs`) Unity olmadan, konsol programı olarak derlenir
ve şehirde saatlerce sürüş birkaç dakikada denenir. Unity açık olsa da çalışır, belleği yormaz.

```bash
cd tools/headless
dotnet build -c Release -o out1 && dotnet build-server shutdown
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

`Planner.cs`'teki model kamera resmi yerine arabanın algıladığı 62 sayıyı alır; bu yüzden öğrenme döngüsünün
tamamı burada, Unity'siz çalışır (5 tur yaklaşık bir saat, numpy yeter):

```bash
./plan_loop.sh out1 5               # kayıt -> eğitim -> 16 test sürüşü -> kendi sürerken kayıt (DAgger) -> ... -> sınav
                                    # sonuç: train/planner/curve.txt, planner.bytes (Play'de I tuşu için Resources'a da kopyalanır)
python ../plan_report.py            # train/planner/report.html
./plan_try.sh out1 ../../train/planner/planner.bytes    # tek modeli 16 test sürüşünde dene: müdahale başına metre,
                                    # sebepler, ve model fren yapmadığında otopilot NEYE fren yapıyordu
PLAN=record POUT=x.bin ./out1/h.exe 4 1001,1002     # otopilot sürer, saniyede 5 satır (62 girdi + direksiyon, pedal, kim sürdü)
PLAN=drive PNET=w.bytes PDBG=1 ./out1/h.exe 5 9001  # model sürer; her müdahalede gördükleri ve sebebi
PLAN=drive PNET=w.bytes PTRACE=25.7 ./out1/h.exe 1 9003   # o saniyeden önceki 5 sn: model, otopilot, ve otopilotun
                                    # hangi araca fren yaptığı (o araç olmasa yapmayacağı)
PLAN=drive PALONE=1 PNET=w.bytes ./out1/h.exe 5 9001    # güvenlik şoförü hiç yok: kaza sayısına bakılır
PLAN=echo ./out1/h.exe 5 9001       # model yerine otopilotun kendi cevabı (bu ölçünün tavanı); PLAN=none: model yok
EMODEL=planner PNET=w.bytes EXAM=3 ./out1/h.exe     # model ehliyet sınavında (EALONE=1: güvenlik şoförsüz)
```

`compile/c2.csproj`: Unity tarafındaki **bütün** kodun (Scripts + Editor) derlenip derlenmediğini Unity'yi
açmadan sınar: `cd compile && dotnet build -c Release`. (Unity'nin `Library/ScriptAssemblies` klasörü dolu olmalı:
proje en az bir kez Unity'de açılmış olmalı.)

Unity başka yerde kuruluysa: `dotnet build -p:UnityManaged="...\\Editor\\Data\\Managed\\UnityEngine"`.

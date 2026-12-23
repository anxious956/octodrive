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
```

`compile/c2.csproj`: Unity tarafındaki **bütün** kodun (Scripts + Editor) derlenip derlenmediğini Unity'yi
açmadan sınar: `cd compile && dotnet build -c Release`. (Unity'nin `Library/ScriptAssemblies` klasörü dolu olmalı:
proje en az bir kez Unity'de açılmış olmalı.)

Unity başka yerde kuruluysa: `dotnet build -p:UnityManaged="...\\Editor\\Data\\Managed\\UnityEngine"`.

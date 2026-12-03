# Sunum Notu ve Resmî Belge – Uygulama Karşılaştırması

Bu belge teslimde kullanılan akademik kararları, dayanaklarını ve gerçek öğrenci kayıtlarına geçilmeden önce bölümle teyit edilecek başlıkları içerir.

## 1. Resmî Belgelerdeki Sayısal Eşikler ve Uygulamadaki Karşılıkları

Uygulama iş kuralları sayısal eşikleri kod içine sabitlemez; koordinatör tarafından sürüm numarası ve resmî dayanak metniyle birlikte `AkademikKosulSurumu` kayıtlarına işlenir. Resmî belgelerde doğrulanan sınırlar ve sistemdeki karşılıkları aşağıdadır:

| Konu | Resmî Belge Hükmü | Sistemdeki Karşılığı | Durum |
| --- | --- | --- | --- |
| **ÇAP Başvuru GANO ve Dönemi** | Selçuk ÇAP Yönergesi m.5/1-d,f: Başvuruda GANO en az **2,75** (+ ilk %20 veya taban puan şartı); 4 yıllık lisansta en erken **3.**, en geç **5.** yarıyıl başı (önlisansta 2.–3.). | Sistem Dekanlık/kurulca kabul edilmiş öğrencileri takip eder; başvuru penceresi sayısal ölçüt olarak (`BasvuruYariyili`) raporlanabilir ancak başvuru kabul jürisi işlevi görmez. | Kabul sonrası kapsamla uyumlu |
| **ÇAP Mezuniyet GANO** | Selçuk ÇAP Yönergesi m.8/1-c (ve YÖK Yönetmeliği m.17/4 100'lük karşılığı 70): Ana daldan en az **2,72** GANO ile mezuniyet. | Koordinatörün tanımladığı ÇAP GANO şartında `NormalEsik` parametresi (`TekEsik` / `DusmeHakki`) olarak tanımlanır. | Parametrik / Uyumlu |
| **ÇAP İlk GANO Düşüşü** | YÖK Yönetmeliği m.17/4 bir defaya mahsus 100 üzerinden **65** alt sınırını anar; Selçuk ÇAP Yönergesi m.9/1-e "bir defaya mahsus **2,50**'nin altına düşebilir; ikinci kez **2,72**'nin altına düşerse kaydı silinir" ifadesini kullanır. | `GanoEsikKontrolu.CapDevam`, `normalEsik`, `altEsik` ve `izinSayisi` parametrelerini alır. İkinci kez normal eşik altına düşülünce `Ihlal` (kırmızı), ilkinde `altEsik` korunarak `Istisna` (sarı) üretilir. İlişik kesme kararı otomatik verilmez, koordinatöre bırakılır. | **Açık Akademik Teyit #1** |
| **ÇAP AKTS ve Üst Üste Kayıtsızlık** | Selçuk ÇAP Yönergesi m.7/2 (ana dal + ortak dahil lisans **240 AKTS**) ve m.9/1-d (mazeretsiz **2 dönem** üst üste ders almama ilişik kesme gerekçesi). | `SayisalOlcut` (`ArdisikKayitsizDonem`, `TamamlananAkts`, `HavuzAkts`) dönem boşluklarını izin kayıtlarını hesaba katarak ölçer; kesin kararı koordinatör kaydeder. | Parametrik / Uyumlu |
| **Yan Dal Başvuru ve Devam GANO** | Selçuk Yan Dal Yönergesi (26/10/2023) m.5/1-ç,d ve m.7/5–8: En erken **3.**, en geç **6.** dönem başında en az **2,50** GANO ile başvuru; devamda ana dal GANO **2,30** altına düşerse, Yan Dal GANO üst üste **2 dönem 2,00** altına düşerse kayıt silinir; sertifika için en az **2,00**. | Yan Dal kural kümesinde ana dal (`TekEsik`, örn. `2,30`) ve Yan Dal (`UstUsteDusukDonem`, örn. ardışık `2` dönem `< 2,00`) ayrı kapsamlar halinde tanımlanır. | Parametrik / Uyumlu |
| **Yan Dal Ders Havuzu ve Seçim AKTS** | Selçuk Yan Dal Yönergesi m.5/1-g: Bölüm **en az 60 AKTS** Yan Dal dersi ilan eder; öğrenci bu havuzdan **en az 30 AKTS ve en az 6 ders** seçer. Ek süre en fazla **2 yarıyıl** (m.7/9). | `SayisalOlcut` üzerinden havuz AKTS, seçilen ders/AKTS sayıları ölçülür. Ağustos 2026 resmî Yan Dal formu boş şablon olduğu için koordinatör öğrenciye özel imzalı ders listesini sisteme işler. | **Açık Akademik Teyit #4** |
| **EEM -> Bilgisayar ÇAP Protokolü** | Kasım 2026 protokolü toplam **135 AKTS** ve 11 dipnot içerir; 4 ve 5 numaralı dipnotlar aynı 5. yarıyıl teknik seçmeli yuvasına bağlanır. | `ProtokolKatalogu` içinde `eem-bilgisayar-20261104` birincil şablon olarak bulunur; 4–5 çakışması tespit edildiğinde koordinatör incelemesi istenir. | **Kasım formu ve mevcut yorum proje kapsamında kabul edildi** |
| **Makine -> Bilgisayar ÇAP Protokolü** | Haziran 2026 protokolü **171 AKTS** ve 2 dipnot içerir; dipnotlar ilgili dersin Bilgisayar Mühendisliği'nde o dönem açılması şartını taşır. | `makine-bilgisayar-20260604` şablonunda dipnotlar `AcilisDogrulamasiGerekli = true` bayrağıyla işaretlenir; inceleme uyarısı üretilir. | **Açık Akademik Teyit #3** |

## 2. Teslimde Uygulanan Akademik Kararlar

- **ÇAP devam koşulu.** Başlangıç alt eşiği 2,50 olarak korunur. Koordinatör yeni bir kural sürümünde eşiği değiştirebilir veya boş bırakabilir. Geçmiş sonuçlar kendi sürümleriyle saklanır. Sistem uyarı üretir ve karar koordinatörde kalır.
- **Makine → Bilgisayar protokolü.** Haziran 2026 şablonu mevcut ve geçmiş kayıtlar için hazırdır. Birinci ve ikinci dipnotta ilgili dersin o dönem açılması onay gerekçesiyle doğrulanır.
- **Yan Dal örnek havuzu.** Lisans kataloğundan derlenen 15 ders ve 62 AKTS’lik liste sentetik sunumda kullanılır. Katalog koordinatörce düzenlenebilir. Öğrenciye uygulanacak imzalı protokol, en az 6 ders ve en az 30 AKTS içerecek şekilde öğrenciye özel kaydedilir.

## 3. Gerçek Kayıtlara Geçmeden Önce Bölüm Teyidi

1. **ÇAP 2,50 Alt Sınır Yorumu:** Selçuk ÇAP Yönergesi m.9/1-e'deki "bir defaya mahsus 2,50'nin altına düşebilir" ifadesi ile YÖK Yönetmeliği m.17/4'teki "bir defaya mahsus 65'e kadar düşebilir" hükmü arasında ilk düşük dönem alt sınırı açısından uygulama farkı bulunup bulunmadığı Bölüm/Fakülte komisyonunca teyit edilmelidir. Mevcut sistem varsayımı olan `2,50` alt sınırı kurumsal yorum teyidi yerine geçmez.
2. **EEM Kasım 2026 Protokolü:** Projede güncel kaynak olarak Kasım formu ve 4–5 numaralı dipnotların mevcut uygulama yorumu esas alınır. İki dipnot aynı teknik seçmeli yükümlülüğüne ikinci kez sayılmaz. Uygulama birlikte kullanım için mevcut koordinatör incelemesini korur.
3. **Makine Haziran 2026 Protokolünün Güncelliği ve Açılış Doğrulaması:** `Protokol - Makineden Bilgisayara - Haziran 2026.pdf` belgesinin yürürlükteki güncel protokol olup olmadığı ile 1–2 numaralı dipnotlardaki "Bilgisayar Mühendisliğinde dersin o dönem açılması" şartının dönem başı açılan ders listesiyle nasıl doğrulanacağı teyit edilmelidir.
4. **Onaylı Yan Dal Ders Havuzu:** `Yan Dal Kabul ve Ders Protokolu ile Ders Kayit Formu - Agustos 2026.pdf` boş şablon olduğundan, Bilgisayar Mühendisliği Bölümü için Kurul/Senato onaylı en az 60 AKTS'lik resmî Yan Dal ders havuzu henüz teslim belgeleri arasında yoktur. Sunum veya yerel testlerde kullanılan Yan Dal ders listeleri **yalnızca sentetik gösterim verisidir**; onaylı kurum havuzu gelene kadar bireysel protokol girişiyle ilerlenir.

## 4. Önerilen Sunum Akışı (10–15 Dakika)

1. **Kabul ve Geriye Dönük Aktarım (Koordinatör):** Sentetik öğrenci kaydının kabul dönemini ve protokolünü açın. Geriye dönük ders/not aktarımında örnek UTF-8 CSV şablonunu indirin, hatalı CSV'de kısmi kayıt yapılmadığını gösterin, ardından geçerli CSV önizlemesini tabloya aktarıp gerekçeyle kaydedin.
2. **Ders Seçimi, Belge Yükleme ve Onay Kilidi (Öğrenci -> Koordinatör):** Öğrenci oturumunda zorunlu/seçmeli ders seçimini, dönem sonu belge eklemeyi ve onaya göndermeyi gösterin. Koordinatör olarak ders listesini ve belgeyi onaylayın; öğrencide düzenleme alanlarının kilitlendiğini doğrulayın.
3. **İzleme ve Denetim İzleri (Bölüm Başkanı):** Bölüm Başkanı ekranında aynı öğrencinin ders, belge ve onay takibi görünümlerini inceleyin; tüm programlar pasifken gösterilen boş durumu, Not Takibi geri dönüş bağlantısını ve `IslemGecmisi` ekranındaki önce/sonra değer değişikliğini gösterin.
4. **Kural Sürümleme ve Güvenlik Özeti:** Akademik Koşullar ekranında resmî dayanaklı yeni bir sürüm kaydedip eski kontrol sonuçlarının kendi hesaplandığı sürüm bilgisini koruduğunu gösterin. HTTP 404/413/429 davranışını ve canlı yayın önkoşullarını özetleyin.

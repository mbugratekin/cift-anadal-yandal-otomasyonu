using CapYandal.Web.Data.Entities;
using CapYandal.Web.Services.DersKaydi;
using Xunit;

namespace CapYandal.Tests;

public sealed class ProtokolIlerlemesiTests
{
    private static DersProtokolu Eem => ProtokolKatalogu.Bul("eem-bilgisayar-20261104")!;

    [Fact]
    public void KisiselListeBosOlsaDaProtokolunTumYukumlulukleriKalir()
    {
        var sonuc = ProtokolIlerlemeKurali.Hesapla(Eem, []);
        Assert.Equal(28, sonuc.Satirlar.Count);
        Assert.Equal(135m, sonuc.KalanAkts);
        Assert.Equal(0, sonuc.TamamlananDers);
        Assert.Contains(sonuc.Satirlar, x => x.Ad.StartsWith("3301156", StringComparison.Ordinal));
    }

    [Fact]
    public void SecmeliTekrarSayilmazVeBaskaYariyilinYuvasiniDoldurmaz()
    {
        var ders = new ProtokolBasarisi("3301561", "Sinyal İşleme", DersTuru.Teknik, 5, 4m, DersDenemeDurumu.Gecti, null);
        var sonuc = ProtokolIlerlemeKurali.Hesapla(Eem, [ders, ders]);
        Assert.Equal(1, sonuc.TamamlananDers);
        Assert.Equal(4m, sonuc.TamamlananAkts);
        Assert.All(sonuc.Satirlar.Where(x => x.Ad.StartsWith("6.", StringComparison.Ordinal)), x => Assert.Null(x.Tamamlayan));
    }

    [Fact]
    public void MuafiyetDogruKaynakKoduylaIslenirVeAyriMuafiyetAyniYuvayiBirDahaSaymaz()
    {
        var ders = new ProtokolBasarisi("3301561", "Sinyal İşleme", null, null, 4m, DersDenemeDurumu.Muaf,
            "Transkriptte 3302758 doğrulandı.");
        var sonuc = ProtokolIlerlemeKurali.Hesapla(Eem, [ders, ders]);
        Assert.Equal(1, sonuc.TamamlananDers);
        Assert.Equal(2, Assert.Single(sonuc.Satirlar, x => x.Tamamlayan is not null).DipnotNo);
        var eksik = ProtokolIlerlemeKurali.Hesapla(Eem, [ders with { Gerekce = "Farklı ders 33027580." }]);
        Assert.Equal(0, eksik.TamamlananDers);
        Assert.Single(eksik.Inceleme);
    }

    [Fact]
    public void BirVeUcNumaraliDipnotBirlikteOnaylanirsaIncelemeBekler()
    {
        var sonuc = ProtokolIlerlemeKurali.Hesapla(Eem, [
            new("3301456", "Mobil Programlama", DersTuru.Zorunlu, 4, 4m, DersDenemeDurumu.Muaf, "Kaynak ders 3302469."),
            new("3301568", "Veri Madenciliği", DersTuru.Teknik, 5, 4m, DersDenemeDurumu.Muaf, "Kaynak ders 3302459.")]);
        Assert.Equal(0, sonuc.TamamlananDers);
        Assert.Single(sonuc.Inceleme);
    }

    [Theory]
    [InlineData(4, "3301574", "3302565")]
    [InlineData(5, "3301565", "3302566")]
    public void OrtakYuvaMuafiyetiTekBasinaDortAktsSayilir(int dipnot, string hedef, string kaynak)
    {
        var sonuc = ProtokolIlerlemeKurali.Hesapla(Eem,
            [new(hedef, "Teknik seçmeli", DersTuru.Teknik, 5, 4m, DersDenemeDurumu.Muaf, $"Kaynak ders {kaynak}.")]);
        Assert.Equal(4m, sonuc.TamamlananAkts);
        Assert.Equal(dipnot, Assert.Single(sonuc.Satirlar, x => x.Tamamlayan is not null).DipnotNo);
        Assert.Empty(sonuc.Inceleme);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DortVeBesBirlikteGirildigindeAyriYuvalaraSayilmaz(bool eskiTanim)
    {
        var tanim = Eem;
        if (eskiTanim)
        {
            var eski = Eem with
            {
                Dipnotlar = Eem.Dipnotlar.Select(x => x.No is 4 or 5 ? x with { TekHakGrubu = null } : x).ToArray()
            };
            var kayit = new ProgramProtokolu { ProtokolSurumu = eski.Surum, TanimJson = ProtokolKatalogu.Kopyala(eski) };
            tanim = Assert.IsType<DersProtokolu>(ProtokolKatalogu.KayitliBelge(kayit));
        }

        var sonuc = ProtokolIlerlemeKurali.Hesapla(tanim, [
            new("3301574", "Nesnelerin İnterneti", DersTuru.Teknik, 5, 4m, DersDenemeDurumu.Muaf, "Kaynak ders 3302565."),
            new("3301565", "Simülasyon ve Modelleme", DersTuru.Teknik, 5, 4m, DersDenemeDurumu.Muaf, "Kaynak ders 3302566."),
            new("3301561", "Sinyal İşleme", DersTuru.Teknik, 5, 4m, DersDenemeDurumu.Muaf, "Kaynak ders 3302758.")]);
        Assert.Equal(4m, sonuc.TamamlananAkts);
        Assert.Equal(2, Assert.Single(sonuc.Satirlar, x => x.Tamamlayan is not null).DipnotNo);
        Assert.Contains("4 ve 5", Assert.Single(sonuc.Inceleme));
    }

    [Fact]
    public void MakineMuafiyetiAcilisDogrulamasiOlmadanSayilmaz()
    {
        var makine = ProtokolKatalogu.Bul("makine-bilgisayar-20260604")!;
        var robotik = new ProtokolBasarisi("3301665", "Robotik", DersTuru.Teknik, 6, 4m,
            DersDenemeDurumu.Muaf, "Kaynak ders: 3303658.");
        Assert.Equal(171m, ProtokolIlerlemeKurali.Hesapla(makine, [robotik]).KalanAkts);
        Assert.Equal(167m, ProtokolIlerlemeKurali.Hesapla(makine,
            [robotik with { Gerekce = robotik.Gerekce + "\nDersin ilgili dönemde açıldığı doğrulandı." }]).KalanAkts);
    }

    [Fact]
    public void YanDalImzaliTanimiKendiYuvaTuruVeToplaminiKorur()
    {
        var girdi = new KisiselProtokolGirdisi
        {
            BelgeAdi = "Örnek imzalı yan dal protokolü", BelgeSurumu = "2026", ToplamAkts = "9",
            ZorunluDersler = "3301156 | Bilgisayar Mühendisliğine Giriş | 4",
            SecmeliYuvalar = "5 | sosyal | 1 | 5"
        };
        var tanim = Assert.IsType<DersProtokolu>(girdi.Oku().Belge);
        var kayit = new ProgramProtokolu { ProtokolSurumu = tanim.Surum, TanimJson = ProtokolKatalogu.Kopyala(tanim) };
        var sakli = Assert.IsType<DersProtokolu>(ProtokolKatalogu.KayitliBelge(kayit));
        Assert.Equal(DersTuru.Sosyal, Assert.Single(sakli.Yuvalar).Tur);
        var ders = new ProtokolBasarisi("ORNEK", "Örnek seçmeli", DersTuru.Sosyal, 5, 5m, DersDenemeDurumu.Gecti, null);
        Assert.Equal(4m, ProtokolIlerlemeKurali.Hesapla(sakli, [ders]).KalanAkts);
        girdi.ToplamAkts = "10";
        Assert.Null(girdi.Oku().Belge);
    }
}

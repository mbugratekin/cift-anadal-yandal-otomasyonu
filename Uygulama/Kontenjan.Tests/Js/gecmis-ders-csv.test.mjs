import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { createRequire } from "node:module";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const defaultCsvPath = path.resolve(__dirname, "../../CapYandal.Web/wwwroot/js/gecmis-ders-csv.js");
const targetPath = process.argv[2] ? path.resolve(process.argv[2]) : defaultCsvPath;
const aktarimJsPath = path.resolve(path.dirname(targetPath), "gecmis-ders-aktarimi.js");

const require = createRequire(import.meta.url);
const csvApi = require(targetPath);

const options = {
    dersler: [
        { id: "d1", kod: "3301156", ad: "Bilgisayar Mühendisliğine Giriş" },
        { id: "d2", kod: "3301256", ad: "Programlama Dili-1" },
        { id: "d3", kod: "3301351", ad: "Nesneye Yönelik Programlama" }
    ],
    donemler: [
        { id: "donem-eski", ad: "2025–2026 Güz" },
        { id: "donem-secili", ad: "2025–2026 Bahar" },
        { id: "donem-sonraki", ad: "2026–2027 Güz" }
    ]
};

const manyCourses = Array.from({ length: 105 }, (_, i) => ({
    id: `c-${i + 1}`,
    kod: `C${String(i + 1).padStart(4, "0")}`,
    ad: `Ders ${i + 1}`
}));

const tests = [
    ["1. Ornek UTF-8 BOM CSV gidis-donus gecerli", () => {
        const sample = csvApi.ornekCsvIcerigi(options, "donem-secili");
        assert.ok(sample.startsWith("\uFEFF"));
        const bytes = Buffer.from(sample, "utf8");
        const res = csvApi.cozumle(bytes, options, "donem-secili");
        assert.equal(res.ok, true);
        assert.equal(res.hatalar.length, 0);
        assert.equal(res.satirlar.length, 3);
        assert.deepEqual(res.satirlar[0], {
            dersId: "d1", kod: "3301156", sayisalNot: "90", not: "AA", durum: "3", gecilenDonemId: "donem-secili"
        });
        assert.deepEqual(res.satirlar[2], {
            dersId: "d3", kod: "3301351", sayisalNot: "", not: "M", durum: "5", gecilenDonemId: ""
        });
    }],
    ["2. Virgul ayirici ve ondalikli sayisal not kabul edilir", () => {
        const raw = "DersKodu,SayisalNot,HarfNotu,DersDurumu,GecilenDonem\n3301156,87.50,BA,Geçti,2025–2026 Güz\n3301256,60,CC,Alındı,\n";
        const res = csvApi.cozumle(raw, options, "donem-secili");
        assert.equal(res.ok, true);
        assert.equal(res.satirlar.length, 2);
        assert.equal(res.satirlar[0].gecilenDonemId, "donem-eski");
        assert.equal(res.satirlar[1].durum, "2");
    }],
    ["3. Yanlis baslik satir numarasinda reddedilir", () => {
        const raw = "Kod;Not;Harf;Durum;Donem\n3301156;90;AA;Geçti;2025–2026 Bahar";
        const res = csvApi.cozumle(raw, options, "donem-secili");
        assert.equal(res.ok, false);
        assert.equal(res.satirlar.length, 0);
        assert.match(res.hatalar[0], /Satır 1:/);
    }],
    ["4. Yanlis sutun sayisi satir numarasiyla reddedilir ve kismi satir donmez", () => {
        const raw = "DersKodu;SayisalNot;HarfNotu;DersDurumu;GecilenDonem\n3301156;90;AA;Geçti;2025–2026 Bahar\n3301256;50;FF;Kaldı";
        const res = csvApi.cozumle(raw, options, "donem-secili");
        assert.equal(res.ok, false);
        assert.equal(res.satirlar.length, 0);
        assert.ok(res.hatalar.some(h => h.includes("Satır 3:") && h.includes("Sütun sayısı 5")));
    }],
    ["5. Katalog disi ders kodu satir numarasiyla reddedilir", () => {
        const raw = "DersKodu;SayisalNot;HarfNotu;DersDurumu;GecilenDonem\n3301999;90;AA;Geçti;2025–2026 Bahar";
        const res = csvApi.cozumle(raw, options, "donem-secili");
        assert.equal(res.ok, false);
        assert.equal(res.satirlar.length, 0);
        assert.ok(res.hatalar.some(h => h.includes("Satır 2:") && h.includes("kataloğunda bulunamadı")));
    }],
    ["6. Mukerrer ders kodu atomik olarak reddedilir", () => {
        const raw = "DersKodu;SayisalNot;HarfNotu;DersDurumu;GecilenDonem\n3301156;90;AA;Geçti;2025–2026 Bahar\n3301156;80;BB;Geçti;2025–2026 Bahar";
        const res = csvApi.cozumle(raw, options, "donem-secili");
        assert.equal(res.ok, false);
        assert.equal(res.satirlar.length, 0);
        assert.ok(res.hatalar.some(h => h.includes("Satır 3:") && h.includes("birden fazla")));
    }],
    ["7. Gecersiz sayisal not ve harf notu reddedilir", () => {
        const raw = "DersKodu;SayisalNot;HarfNotu;DersDurumu;GecilenDonem\n3301156;105;AA;Geçti;2025–2026 Bahar\n3301256;50;ZZ;Kaldı;";
        const res = csvApi.cozumle(raw, options, "donem-secili");
        assert.equal(res.ok, false);
        assert.equal(res.satirlar.length, 0);
        assert.ok(res.hatalar.some(h => h.includes("Satır 2:") && h.includes("0 ile 100")));
        assert.ok(res.hatalar.some(h => h.includes("Satır 3:") && h.includes("Geçersiz harf notu")));
    }],
    ["8. M harf notu ile Muaf disi durum reddedilir", () => {
        const raw = "DersKodu;SayisalNot;HarfNotu;DersDurumu;GecilenDonem\n3301156;;M;Alındı;";
        const res = csvApi.cozumle(raw, options, "donem-secili");
        assert.equal(res.ok, false);
        assert.equal(res.satirlar.length, 0);
        assert.ok(res.hatalar.some(h => h.includes("Satır 2:") && h.includes("Muaf")));
    }],
    ["9. Gecti durumunda bos veya uyumsuz donem reddedilir", () => {
        const raw = "DersKodu;SayisalNot;HarfNotu;DersDurumu;GecilenDonem\n3301156;90;AA;Geçti;\n3301256;85;BA;Geçti;2026–2027 Güz";
        const res = csvApi.cozumle(raw, options, "donem-secili");
        assert.equal(res.ok, false);
        assert.equal(res.satirlar.length, 0);
        assert.ok(res.hatalar.some(h => h.includes("Satır 2:") && h.includes("geçilen dönem")));
        assert.ok(res.hatalar.some(h => h.includes("Satır 3:") && h.includes("önceki bir dönem olamaz")));
    }],
    ["10. 100 satir siniri korunur (101. satirda ret, 0 kismi satir)", () => {
        const rows = ["DersKodu;SayisalNot;HarfNotu;DersDurumu;GecilenDonem"];
        for (let i = 0; i < 101; i++) {
            rows.push(`${manyCourses[i].kod};80;BB;Geçti;2025–2026 Bahar`);
        }
        const res = csvApi.cozumle(rows.join("\n"), { dersler: manyCourses, donemler: options.donemler }, "donem-secili");
        assert.equal(res.ok, false);
        assert.equal(res.satirlar.length, 0);
        assert.ok(res.hatalar[0].includes("En fazla 100 ders satırı"));
    }],
    ["11. 262144 bayt ustu dosya reddedilir", () => {
        const big = new Uint8Array(csvApi.MAX_BYTES + 1);
        big.fill(65);
        const res = csvApi.cozumle(big, options, "donem-secili");
        assert.equal(res.ok, false);
        assert.equal(res.satirlar.length, 0);
        assert.ok(res.hatalar[0].includes("bayt sınırını aşıyor"));
    }],
    ["12. Gecersiz UTF-8 bayt dizisi reddedilir", () => {
        const badUtf8 = new Uint8Array([0xFF, 0xFE, 0x41]);
        const res = csvApi.cozumle(badUtf8, options, "donem-secili");
        assert.equal(res.ok, false);
        assert.equal(res.satirlar.length, 0);
        assert.ok(res.hatalar[0].includes("UTF-8"));
    }],
    ["13. Hatali dosyada satirlar bos doner ve aktarim betigi taslagi korur", () => {
        const mixed = "DersKodu;SayisalNot;HarfNotu;DersDurumu;GecilenDonem\n3301156;90;AA;Geçti;2025–2026 Bahar\n3301999;90;AA;Geçti;2025–2026 Bahar";
        const res = csvApi.cozumle(mixed, options, "donem-secili");
        assert.equal(res.ok, false);
        assert.equal(res.satirlar.length, 0);
        const js = fs.readFileSync(aktarimJsPath, "utf8");
        assert.match(js, /if\s*\(!result\.ok\)\s*\{\s*setCsvFeedback\(result\.hatalar,\s*true\);\s*csvFile\.value\s*=\s*"";\s*return;\s*\}/);
        assert.match(js, /if\s*\(taslakDoluMu\(\)\)\s*\{[\s\S]*?pendingCsvRows\s*=\s*result\.satirlar;/);
    }]
];

let passed = 0;
for (const [name, fn] of tests) {
    fn();
    passed++;
    console.log(`PASS: ${name}`);
}
console.log(`SUMMARY: Passed=${passed} Failed=0 Total=${tests.length}`);

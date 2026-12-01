using System;
using System.Data.SqlClient;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Web.Mvc;
using DatVeXemPhimWeb.Models;
using QRCoder;

namespace DatVeXemPhimWeb.Controllers
{
    public class VeDienTuController : KhachHangController
    {
        [HttpGet]
        public ActionResult Index(int id)
        {
            if (!DuocMoDon(id))
                return HttpNotFound();

            Response.Cache.SetNoStore();

            using (var db = new DatVeXemPhimEntities())
            {
                var danhSachVe = db.Database.SqlQuery<DongVeDienTu>(@"
                    SELECT
                        d.MaDonDatVe,
                        p.TenPhim,
                        r.TenRap,
                        pc.TenPhong,
                        sc.BatDauLuc,
                        g.HangGhe,
                        g.SoGhe,
                        ct.DonGiaLucDat,
                        ct.MaTraCuu,
                        ct.SoatLuc
                    FROM dbo.DonDatVe AS d
                    JOIN dbo.SuatChieu AS sc
                        ON sc.MaSuatChieu = d.MaSuatChieu
                    JOIN dbo.Phim AS p ON p.MaPhim = sc.MaPhim
                    JOIN dbo.PhongChieu AS pc ON pc.MaPhong = sc.MaPhong
                    JOIN dbo.Rap AS r ON r.MaRap = pc.MaRap
                    JOIN dbo.ChiTietDatGhe AS ct
                        ON ct.MaDonDatVe = d.MaDonDatVe
                    JOIN dbo.Ghe AS g ON g.MaGhe = ct.MaGhe
                    WHERE d.MaDonDatVe = @Don
                      AND d.TrangThaiDon = 1
                      AND ct.MaTraCuu IS NOT NULL
                      AND ct.PhatHanhLuc IS NOT NULL
                    ORDER BY g.HangGhe, g.SoGhe;",
                    new SqlParameter("@Don", id)
                ).ToList();

                if (danhSachVe.Count == 0)
                {
                    TempData["ThongBaoKetQuaThanhToan"] =
                        "Đơn này hiện chưa có vé điện tử có thể xem.";

                    return RedirectToAction("XacNhan", "SoDoGhe",
                        new { id = id });
                }

                using (var taoQr = new QRCodeGenerator())
                {
                    foreach (var ve in danhSachVe.Where(x => !x.SoatLuc.HasValue))
                    {
                        using (var duLieu = taoQr.CreateQrCode(
                            ve.MaTraCuu, QRCodeGenerator.ECCLevel.M))
                        using (var qr = new QRCode(duLieu))
                        using (var anh = qr.GetGraphic(6))
                        using (var boDem = new MemoryStream())
                        {
                            anh.Save(boDem, ImageFormat.Png);
                            ve.AnhQrBase64 = Convert.ToBase64String(boDem.ToArray());
                        }
                    }
                }

                return View(danhSachVe);
            }
        }
    }

    public class DongVeDienTu
    {
        public int MaDonDatVe { get; set; }
        public string TenPhim { get; set; }
        public string TenRap { get; set; }
        public string TenPhong { get; set; }
        public DateTime BatDauLuc { get; set; }
        public string HangGhe { get; set; }
        public int SoGhe { get; set; }
        public decimal DonGiaLucDat { get; set; }
        public string MaTraCuu { get; set; }
        public DateTime? SoatLuc { get; set; }
        public string AnhQrBase64 { get; set; }
    }
}
using System;
using System.Data.SqlClient;
using System.Linq;
using System.Web.Mvc;
using DatVeXemPhimWeb.Models;

namespace DatVeXemPhimWeb.Controllers
{
    public class LichSuDatVeController : KhachHangController
    {
        [HttpGet]
        public ActionResult Index()
        {
            if (!User.Identity.IsAuthenticated)
                return RedirectToAction("Index", "TaiKhoan");

            var maKhachHang = LayMaKhachHang();

            if (maKhachHang == 0)
                return HttpNotFound();

            Response.Cache.SetNoStore();

            const string sql = @"
                DECLARE @BayGio datetime2 = SYSDATETIME();

                SELECT
                    d.MaDonDatVe,
                    p.TenPhim,
                    r.TenRap,
                    pc.TenPhong,
                    sc.BatDauLuc,
                    d.TongTien,
                    CASE
                        WHEN d.TrangThaiDon = 1 THEN 1
                        WHEN d.TrangThaiDon = 2 THEN 2
                        WHEN d.TrangThaiDon = 0
                         AND EXISTS (
                            SELECT 1
                            FROM dbo.ChiTietDatGhe AS ct
                            WHERE ct.MaDonDatVe = d.MaDonDatVe
                         )
                         AND NOT EXISTS (
                            SELECT 1
                            FROM dbo.ChiTietDatGhe AS ct
                            WHERE ct.MaDonDatVe = d.MaDonDatVe
                              AND NOT EXISTS (
                                  SELECT 1
                                  FROM dbo.SuatChieuGhe AS sg
                                  WHERE sg.MaSuatChieu = d.MaSuatChieu
                                    AND sg.MaGhe = ct.MaGhe
                                    AND sg.MaDonDatVe = d.MaDonDatVe
                                    AND sg.TrangThai = 1
                                    AND sg.HetHanGiuLuc > @BayGio
                              )
                         )
                        THEN 0
                        ELSE 3
                    END AS TrangThaiHienThi
                FROM dbo.DonDatVe AS d
                JOIN dbo.SuatChieu AS sc
                    ON sc.MaSuatChieu = d.MaSuatChieu
                JOIN dbo.Phim AS p ON p.MaPhim = sc.MaPhim
                JOIN dbo.PhongChieu AS pc ON pc.MaPhong = sc.MaPhong
                JOIN dbo.Rap AS r ON r.MaRap = pc.MaRap
                WHERE d.MaTaiKhoan = @Khach
                ORDER BY d.TaoLuc DESC, d.MaDonDatVe DESC;";

            using (var db = new DatVeXemPhimEntities())
            {
                var danhSachDon = db.Database.SqlQuery<DongLichSuDatVe>(
                    sql, new SqlParameter("@Khach", maKhachHang)
                ).ToList();

                return View(danhSachDon);
            }
        }
    }

    public class DongLichSuDatVe
    {
        public int MaDonDatVe { get; set; }
        public string TenPhim { get; set; }
        public string TenRap { get; set; }
        public string TenPhong { get; set; }
        public DateTime BatDauLuc { get; set; }
        public decimal TongTien { get; set; }
        public int TrangThaiHienThi { get; set; }
    }
}
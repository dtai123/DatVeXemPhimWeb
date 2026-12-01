using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using System.Web.Mvc;
using DatVeXemPhimWeb.Models;

namespace DatVeXemPhimWeb.Controllers
{
    public class HomeController : Controller
    {
        // Dùng cùng điều kiện khi tải danh sách và khi khách bấm Chọn ghế.
        private const string DieuKienDatVe = @"
            sc.TrangThai = 1
            AND p.TrangThai = 1
            AND p.AnhPoster IS NOT NULL
            AND sc.BatDauLuc > @BayGio
            AND EXISTS (
                SELECT 1
                FROM dbo.SuatChieuGhe AS sg
                WHERE sg.MaSuatChieu = sc.MaSuatChieu
                  AND (
                      sg.TrangThai = 0
                      OR (sg.TrangThai = 1 AND sg.HetHanGiuLuc <= @BayGio)
                  )
            )";

        [HttpGet]
        public ActionResult Index()
        {
            using (var db = new DatVeXemPhimEntities())
            {
                var model = new TrangChuDatVe
                {
                    Phim = db.Database.SqlQuery<PhimTrangChu>(@"
                        DECLARE @BayGio datetime2 = SYSDATETIME();
                        DECLARE @HomNay date = CONVERT(date, @BayGio);

                        SELECT p.MaPhim, p.TenPhim, p.TheLoai,
                               p.ThoiLuongPhut, p.NgayKhoiChieu,
                               p.NamPhatHanh, p.AnhPoster,
                               CAST(CASE WHEN p.NgayKhoiChieu > @HomNay
                                         THEN 1 ELSE 0 END AS bit) AS SapChieu
                        FROM dbo.Phim AS p
                        WHERE p.TrangThai = 1
                          AND p.AnhPoster IS NOT NULL
                          AND (
                              p.NgayKhoiChieu > @HomNay
                              OR EXISTS (
                                  SELECT 1
                                  FROM dbo.SuatChieu AS sc
                                  WHERE sc.MaPhim = p.MaPhim
                                    AND sc.TrangThai = 1
                                    AND sc.BatDauLuc > @BayGio
                                    AND EXISTS (
                                        SELECT 1 FROM dbo.SuatChieuGhe AS sg
                                        WHERE sg.MaSuatChieu = sc.MaSuatChieu
                                    )
                              )
                          )
                        ORDER BY p.NgayKhoiChieu, p.MaPhim;").ToList(),

                    SuatChieu = db.Database.SqlQuery<SuatDatVeNhanh>(@"
                        DECLARE @BayGio datetime2 = SYSDATETIME();

                        SELECT sc.MaSuatChieu, sc.BatDauLuc,
                               p.MaPhim, p.TenPhim,
                               r.MaRap, r.TenRap, pc.TenPhong
                        FROM dbo.SuatChieu AS sc
                        JOIN dbo.Phim AS p ON p.MaPhim = sc.MaPhim
                        JOIN dbo.PhongChieu AS pc ON pc.MaPhong = sc.MaPhong
                        JOIN dbo.Rap AS r ON r.MaRap = pc.MaRap
                        WHERE " + DieuKienDatVe + @"
                        ORDER BY sc.BatDauLuc, r.TenRap, p.TenPhim,
                                 sc.MaSuatChieu;").ToList()
                };

                return View(model);
            }
        }

        [HttpGet]
        public ActionResult DatVeNhanh(int? maSuatChieu)
        {
            if (!maSuatChieu.HasValue || maSuatChieu.Value <= 0)
                return BaoSuatKhongKhaDung();

            using (var db = new DatVeXemPhimEntities())
            {
                var hopLe = db.Database.SqlQuery<int>(@"
                    DECLARE @BayGio datetime2 = SYSDATETIME();

                    SELECT COUNT(*)
                    FROM dbo.SuatChieu AS sc
                    JOIN dbo.Phim AS p ON p.MaPhim = sc.MaPhim
                    WHERE sc.MaSuatChieu = @Suat AND " + DieuKienDatVe + ";",
                    new SqlParameter("@Suat", maSuatChieu.Value)
                ).Single() == 1;

                if (!hopLe)
                    return BaoSuatKhongKhaDung();
            }

            return RedirectToAction("Index", "SoDoGhe",
                new { id = maSuatChieu.Value });
        }

        public ActionResult About()
        {
            return View();
        }

        public ActionResult Contact()
        {
            return View();
        }

        private ActionResult BaoSuatKhongKhaDung()
        {
            TempData["ThongBaoDatVeNhanh"] =
                "Suất chiếu này không còn khả dụng. Bạn hãy chọn suất khác.";
            return RedirectToAction("Index");
        }
    }

    public class TrangChuDatVe
    {
        public List<PhimTrangChu> Phim { get; set; }
        public List<SuatDatVeNhanh> SuatChieu { get; set; }
    }

    public class PhimTrangChu
    {
        public int MaPhim { get; set; }
        public string TenPhim { get; set; }
        public string TheLoai { get; set; }
        public int ThoiLuongPhut { get; set; }
        public DateTime NgayKhoiChieu { get; set; }
        public short? NamPhatHanh { get; set; }
        public string AnhPoster { get; set; }
        public bool SapChieu { get; set; }
    }

    public class SuatDatVeNhanh
    {
        public int MaSuatChieu { get; set; }
        public DateTime BatDauLuc { get; set; }
        public int MaPhim { get; set; }
        public string TenPhim { get; set; }
        public int MaRap { get; set; }
        public string TenRap { get; set; }
        public string TenPhong { get; set; }
    }
}
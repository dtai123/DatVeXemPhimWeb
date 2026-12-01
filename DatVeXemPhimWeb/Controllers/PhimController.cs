using System.Data;
using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using System.Web.Mvc;
using DatVeXemPhimWeb.Models;

namespace DatVeXemPhimWeb.Controllers
{
    public class PhimController : Controller
    {
        [HttpGet]
        public ActionResult Index(string q = null)
        {
            var tuKhoa = (q ?? "").Trim();
            if (tuKhoa.Length > 100)
                tuKhoa = tuKhoa.Substring(0, 100);

            ViewBag.TuKhoa = tuKhoa;
            using (var db = new DatVeXemPhimEntities())
            {
                var danhSach = db.Database.SqlQuery<DongPhim>(@"
                    DECLARE @BayGio datetime2 = SYSDATETIME();
                    DECLARE @HomNay date = CONVERT(date, @BayGio);

                    SELECT p.MaPhim, p.TenPhim, p.TheLoai,
                           p.ThoiLuongPhut, p.NgayKhoiChieu, p.AnhPoster,
                           CAST(CASE WHEN p.NgayKhoiChieu > @HomNay
                                     THEN 1 ELSE 0 END AS bit) AS SapChieu
                    FROM dbo.Phim AS p
                    WHERE p.TrangThai = 1
                      AND (
                          @TuKhoa = N''
                          OR CHARINDEX(@TuKhoa, p.TenPhim COLLATE Vietnamese_100_CI_AI) > 0
                          OR CHARINDEX(@TuKhoa, p.TheLoai COLLATE Vietnamese_100_CI_AI) > 0
                      )
                      AND (
                          p.NgayKhoiChieu > @HomNay
                          OR EXISTS (
                              SELECT 1
                              FROM dbo.SuatChieu AS sc
                              WHERE sc.MaPhim = p.MaPhim
                                AND sc.TrangThai = 1
                                AND sc.BatDauLuc > @BayGio
                          )
                      )
                    ORDER BY p.NgayKhoiChieu, p.TenPhim;",
                    new SqlParameter("@TuKhoa", SqlDbType.NVarChar, 100) { Value = tuKhoa }
                ).ToList();

                return View(danhSach);
            }
        }

        [HttpGet]
        public ActionResult ChiTiet(int id = 0)
        {
            if (id <= 0)
                return RedirectToAction("Index");

            using (var db = new DatVeXemPhimEntities())
            {
                var phim = db.Database.SqlQuery<ChiTietPhim>(@"
                    SELECT MaPhim, TenPhim, TheLoai, ThoiLuongPhut,
                           NgayKhoiChieu, DaoDien, DienVien, MoTa, LinkTrailer,
NamPhatHanh, AnhPoster
                    FROM dbo.Phim
                    WHERE MaPhim = @Phim AND TrangThai = 1;",
                    new SqlParameter("@Phim", id)
                ).SingleOrDefault();

                if (phim == null)
                    return HttpNotFound();

                Uri trailer;
                if (!Uri.TryCreate(phim.LinkTrailer, UriKind.Absolute, out trailer)
                    || trailer.Scheme != Uri.UriSchemeHttps)
                {
                    phim.LinkTrailer = null;
                }

                phim.LichChieu = db.Database.SqlQuery<DongLichChieu>(@"
                    SELECT sc.MaSuatChieu, sc.BatDauLuc,
                           r.MaRap, r.TenRap, r.DiaChi, pc.TenPhong
                    FROM dbo.SuatChieu AS sc
                    JOIN dbo.PhongChieu AS pc ON pc.MaPhong = sc.MaPhong
                    JOIN dbo.Rap AS r ON r.MaRap = pc.MaRap
                    WHERE sc.MaPhim = @Phim
                      AND sc.TrangThai = 1
                      AND sc.BatDauLuc > SYSDATETIME()
                      AND EXISTS (
                          SELECT 1
                          FROM dbo.SuatChieuGhe AS sg
                          WHERE sg.MaSuatChieu = sc.MaSuatChieu
                      )
                    ORDER BY sc.BatDauLuc, r.TenRap, pc.TenPhong;",
                    new SqlParameter("@Phim", id)
                ).ToList();

                return View(phim);
            }
        }
    }

    public class DongPhim
    {
        public int MaPhim { get; set; }
        public string TenPhim { get; set; }
        public string TheLoai { get; set; }
        public int ThoiLuongPhut { get; set; }
        public DateTime NgayKhoiChieu { get; set; }
        public string AnhPoster { get; set; }
        public bool SapChieu { get; set; }
    }

    public class ChiTietPhim
    {
        public int MaPhim { get; set; }
        public string TenPhim { get; set; }
        public string TheLoai { get; set; }
        public int ThoiLuongPhut { get; set; }
        public DateTime NgayKhoiChieu { get; set; }
        public short? NamPhatHanh { get; set; }
        public string AnhPoster { get; set; }
        public string DaoDien { get; set; }
        public string DienVien { get; set; }
        public string MoTa { get; set; }
        public string LinkTrailer { get; set; }
        public List<DongLichChieu> LichChieu { get; set; }
    }

    public class DongLichChieu
    {
        public int MaSuatChieu { get; set; }
        public DateTime BatDauLuc { get; set; }
        public int MaRap { get; set; }
        public string TenRap { get; set; }
        public string DiaChi { get; set; }
        public string TenPhong { get; set; }
    }
}
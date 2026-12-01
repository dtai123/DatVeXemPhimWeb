using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using System.Web.Mvc;
using DatVeXemPhimWeb.Models;

namespace DatVeXemPhimWeb.Controllers
{
    public class SoDoGheController : KhachHangController
    {
        [HttpGet]
        public ActionResult Index(int id = 1)
        {
            ViewBag.MaSuatChieu = id;
            return View(LaySoDoGhe(id));
        }

        [HttpGet]
        public ActionResult TrangThaiGhe(int id = 0)
        {
            if (id <= 0)
                return HttpNotFound();

            Response.Cache.SetCacheability(System.Web.HttpCacheability.NoCache);
            Response.Cache.SetNoStore();

            var trangThai = LaySoDoGhe(id).Select(ghe => new
            {
                ghe.MaGhe,
                ghe.LoaiGhe,
                ghe.GiaVe,
                ghe.TrangThaiHienThi
            }).ToList();

            return Json(trangThai, JsonRequestBehavior.AllowGet);
        }

        private List<DongSoDoGhe> LaySoDoGhe(int id)
        {
            const string sql = @"
                DECLARE @BayGio datetime2 = SYSDATETIME();

                SELECT
                    g.MaGhe,
                    g.HangGhe,
                    g.SoGhe,
                    CASE g.LoaiGhe
                        WHEN 1 THEN N'Thường'
                        WHEN 2 THEN N'VIP'
                    END AS LoaiGhe,
                    CASE g.LoaiGhe
                        WHEN 1 THEN sc.GiaVeThuong
                        WHEN 2 THEN sc.GiaVeVIP
                    END AS GiaVe,
                    CASE
                        WHEN sg.TrangThai = 2 THEN N'Đã bán'
                        WHEN sg.TrangThai = 1 AND sg.HetHanGiuLuc > @BayGio
                            THEN N'Đang giữ'
                        ELSE N'Trống'
                    END AS TrangThaiHienThi
                FROM dbo.SuatChieuGhe AS sg
                JOIN dbo.SuatChieu AS sc
                    ON sc.MaSuatChieu = sg.MaSuatChieu
                JOIN dbo.Ghe AS g
                    ON g.MaGhe = sg.MaGhe AND g.MaPhong = sc.MaPhong
                WHERE sg.MaSuatChieu = @Suat
                ORDER BY g.HangGhe, g.SoGhe;";

            using (var db = new DatVeXemPhimEntities())
            {
                return db.Database.SqlQuery<DongSoDoGhe>(
                    sql, new SqlParameter("@Suat", id)
                ).ToList();
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult GiuGhe(int id, int[] maGhe)
        {
            if (!User.Identity.IsAuthenticated)
                return RedirectToAction("Index", "TaiKhoan", new { maSuatChieu = id });

            var maKhachHang = LayMaKhachHang();

            if (maKhachHang == 0)
            {
                TempData["ThongBao"] = "Bạn cần dùng tài khoản khách hàng để đặt vé.";
                return RedirectToAction("Index", new { id = id });
            }

            var danhSachGhe = (maGhe ?? new int[0])
                .Distinct()
                .OrderBy(x => x)
                .ToArray();

            if (id <= 0 || danhSachGhe.Length == 0 || danhSachGhe.Any(x => x <= 0))
            {
                TempData["ThongBao"] = "Bạn hãy chọn ít nhất một ghế hợp lệ.";
                return RedirectToAction("Index", new { id = id });
            }

            using (var db = new DatVeXemPhimEntities())
            using (var giaoDich = db.Database.BeginTransaction())
            {
                var maSuat = db.Database.SqlQuery<int>(@"
                    SELECT MaSuatChieu
                    FROM dbo.SuatChieu WITH (UPDLOCK, HOLDLOCK)
                    WHERE MaSuatChieu = @Suat
                      AND TrangThai = 1
                      AND BatDauLuc > SYSDATETIME();",
                    new SqlParameter("@Suat", id)
                ).SingleOrDefault();

                if (maSuat == 0)
                {
                    giaoDich.Rollback();
                    TempData["ThongBao"] = "Suất chiếu này đã ngừng nhận đặt vé.";
                    return RedirectToAction("Index", new { id = id });
                }

                var maDon = db.Database.SqlQuery<int>(@"
    INSERT dbo.DonDatVe
        (MaTaiKhoan, MaSuatChieu, TongTien, TrangThaiDon)
    OUTPUT INSERTED.MaDonDatVe
    SELECT MaTaiKhoan, @Suat, 0, 0
    FROM dbo.TaiKhoan
    WHERE MaTaiKhoan = @Khach
      AND VaiTro = 1
      AND TrangThai = 1;",
    new SqlParameter("@Suat", id),
    new SqlParameter("@Khach", maKhachHang)
).SingleOrDefault();

                if (maDon == 0)
                {
                    giaoDich.Rollback();
                    TempData["ThongBao"] = "Tài khoản khách hàng không còn hoạt động.";
                    return RedirectToAction("Index", new { id = id });
                }

                var hetHan = db.Database.SqlQuery<DateTime>(@"
                    SELECT CAST(DATEADD(minute, 5, SYSDATETIME()) AS datetime2(0));"
                ).Single();

                foreach (var ghe in danhSachGhe)
                {
                    var soDong = db.Database.SqlQuery<int>(@"
                        UPDATE sg
                        SET TrangThai = 1,
                            MaDonDatVe = @Don,
                            HetHanGiuLuc = @HetHan
                        FROM dbo.SuatChieuGhe AS sg
                        JOIN dbo.SuatChieu AS sc
                            ON sc.MaSuatChieu = sg.MaSuatChieu
                        JOIN dbo.Ghe AS g
                            ON g.MaGhe = sg.MaGhe AND g.MaPhong = sc.MaPhong
                        WHERE sg.MaSuatChieu = @Suat
                          AND sg.MaGhe = @Ghe
                          AND (
                              sg.TrangThai = 0
                              OR (sg.TrangThai = 1
                                  AND sg.HetHanGiuLuc <= SYSDATETIME())
                          );

                        SELECT @@ROWCOUNT;",
                        new SqlParameter("@Don", maDon),
                        new SqlParameter("@HetHan", SqlDbType.DateTime2)
                        {
                            Value = hetHan
                        },
                        new SqlParameter("@Suat", id),
                        new SqlParameter("@Ghe", ghe)
                    ).Single();

                    if (soDong != 1)
                    {
                        giaoDich.Rollback();
                        TempData["ThongBao"] =
                            "Có ghế không còn khả dụng. Bạn hãy chọn lại.";
                        return RedirectToAction("Index", new { id = id });
                    }

                    db.Database.ExecuteSqlCommand(@"
                        INSERT dbo.ChiTietDatGhe
                            (MaDonDatVe, MaGhe, DonGiaLucDat)
                        SELECT @Don, g.MaGhe,
                               CASE g.LoaiGhe
                                   WHEN 1 THEN sc.GiaVeThuong
                                   WHEN 2 THEN sc.GiaVeVIP
                               END
                        FROM dbo.Ghe AS g
                        JOIN dbo.SuatChieu AS sc ON sc.MaSuatChieu = @Suat
                        WHERE g.MaGhe = @Ghe;",
                        new SqlParameter("@Don", maDon),
                        new SqlParameter("@Suat", id),
                        new SqlParameter("@Ghe", ghe));
                }

                db.Database.ExecuteSqlCommand(@"
                    UPDATE dbo.DonDatVe
                    SET TongTien = (
                        SELECT SUM(DonGiaLucDat)
                        FROM dbo.ChiTietDatGhe
                        WHERE MaDonDatVe = @Don
                    )
                    WHERE MaDonDatVe = @Don;",
                    new SqlParameter("@Don", maDon));

                giaoDich.Commit();

                return RedirectToAction("XacNhan", new { id = maDon });
            }
        }

        [HttpGet]
        public ActionResult XacNhan(int id = 0)
        {
            if (!User.Identity.IsAuthenticated)
                return RedirectToAction("Index", "TaiKhoan");

            if (id <= 0)
            {
                TempData["ThongBao"] = "Bạn hãy chọn và giữ ghế trước.";
                return RedirectToAction("Index");
            }

            if (!DuocMoDon(id))
                return HttpNotFound();

            Response.Cache.SetNoStore();

            const string sql = @"
                DECLARE @BayGio datetime2 = SYSDATETIME();

                SELECT
                    d.MaDonDatVe,
                    d.MaSuatChieu,
                    d.TrangThaiDon,
                    CAST(CASE WHEN EXISTS (
                        SELECT 1 FROM dbo.ThanhToan AS t
                        WHERE t.MaDonDatVe = d.MaDonDatVe
                          AND t.TrangThaiThanhToan = 0
                    ) THEN 1 ELSE 0 END AS bit) AS DangChoThanhToan,
                    d.TongTien,
                    p.TenPhim,
                    r.TenRap,
                    pc.TenPhong,
                    sc.BatDauLuc,
                    g.HangGhe,
                    g.SoGhe,
                    ct.DonGiaLucDat,
                    CASE
                        WHEN d.TrangThaiDon = 0
                         AND sg.MaDonDatVe = d.MaDonDatVe
                         AND sg.TrangThai = 1
                         AND sg.HetHanGiuLuc > @BayGio
                        THEN DATEDIFF(second, @BayGio, sg.HetHanGiuLuc)
                        ELSE 0
                    END AS GiayConLai
                FROM dbo.DonDatVe AS d
                JOIN dbo.SuatChieu AS sc ON sc.MaSuatChieu = d.MaSuatChieu
                JOIN dbo.Phim AS p ON p.MaPhim = sc.MaPhim
                JOIN dbo.PhongChieu AS pc ON pc.MaPhong = sc.MaPhong
                JOIN dbo.Rap AS r ON r.MaRap = pc.MaRap
                JOIN dbo.ChiTietDatGhe AS ct ON ct.MaDonDatVe = d.MaDonDatVe
                JOIN dbo.Ghe AS g ON g.MaGhe = ct.MaGhe
                LEFT JOIN dbo.SuatChieuGhe AS sg
                    ON sg.MaSuatChieu = d.MaSuatChieu AND sg.MaGhe = ct.MaGhe
                WHERE d.MaDonDatVe = @Don
                ORDER BY g.HangGhe, g.SoGhe;";

            using (var db = new DatVeXemPhimEntities())
            {
                var cacGhe = db.Database.SqlQuery<DongXacNhanDon>(
                    sql, new SqlParameter("@Don", id)
                ).ToList();

                if (cacGhe.Count == 0)
                    return HttpNotFound();

                return View(cacGhe);
            }
        }
    }

    public class DongSoDoGhe
    {
        public int MaGhe { get; set; }
        public string HangGhe { get; set; }
        public int SoGhe { get; set; }
        public string LoaiGhe { get; set; }
        public decimal GiaVe { get; set; }
        public string TrangThaiHienThi { get; set; }
    }

    public class DongXacNhanDon
    {
        public int MaDonDatVe { get; set; }
        public int MaSuatChieu { get; set; }
        public byte TrangThaiDon { get; set; }
        public bool DangChoThanhToan { get; set; }
        public decimal TongTien { get; set; }
        public string TenPhim { get; set; }
        public string TenRap { get; set; }
        public string TenPhong { get; set; }
        public DateTime BatDauLuc { get; set; }
        public string HangGhe { get; set; }
        public int SoGhe { get; set; }
        public decimal DonGiaLucDat { get; set; }
        public int GiayConLai { get; set; }
    }
}
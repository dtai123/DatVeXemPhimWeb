using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using System.Web.Mvc;
using DatVeXemPhimWeb.Models;

namespace DatVeXemPhimWeb.Controllers
{
    [Authorize]
    public class QuanTriBaoCaoController : Controller
    {
        private const string DieuKienLoc = @"
            (@Rap IS NULL OR r.MaRap = @Rap)
            AND (@Phim IS NULL OR p.MaPhim = @Phim)";

        [HttpGet]
        public ActionResult Index(string tuNgay, string denNgay,
            int? maRap, int? maPhim)
        {
            using (var db = new DatVeXemPhimEntities())
            {
                var laQuanTriVien = db.Database.SqlQuery<int>(@"
                    SELECT COUNT(*)
                    FROM dbo.TaiKhoan
                    WHERE TenDangNhap = @Ten
                      AND VaiTro = 3 AND TrangThai = 1;",
                    new SqlParameter("@Ten", User.Identity.Name)
                ).Single() == 1;

                if (!laQuanTriVien)
                    return HttpNotFound();

                Response.Cache.SetNoStore();

                var homNay = db.Database.SqlQuery<DateTime>(
                    "SELECT CONVERT(date, SYSDATETIME());").Single();

                var batDau = homNay.AddDays(-6);
                var ketThuc = homNay.AddDays(7);
                string thongBao = null;

                if (!string.IsNullOrWhiteSpace(tuNgay) ||
                    !string.IsNullOrWhiteSpace(denNgay))
                {
                    DateTime ngayTu;
                    DateTime ngayDen;

                    if (DateTime.TryParseExact(tuNgay, "yyyy-MM-dd",
                            CultureInfo.InvariantCulture, DateTimeStyles.None, out ngayTu)
                        && DateTime.TryParseExact(denNgay, "yyyy-MM-dd",
                            CultureInfo.InvariantCulture, DateTimeStyles.None, out ngayDen)
                        && ngayTu <= ngayDen && ngayDen < DateTime.MaxValue.Date)
                    {
                        batDau = ngayTu;
                        ketThuc = ngayDen;
                    }
                    else
                    {
                        thongBao = "Khoảng ngày chưa hợp lệ. Đang hiển thị khoảng ngày mặc định.";
                    }
                }

                var denLoaiTru = ketThuc.AddDays(1);

                var model = new TrangQuanTriBaoCao
                {
                    TuNgay = batDau,
                    DenNgay = ketThuc,
                    MaRap = maRap,
                    MaPhim = maPhim,
                    ThongBao = thongBao,

                    DanhSachRap = db.Database.SqlQuery<BoLocBaoCao>(@"
                        SELECT MaRap AS Ma, TenRap AS Ten
                        FROM dbo.Rap
                        ORDER BY TenRap;").ToList(),

                    DanhSachPhim = db.Database.SqlQuery<BoLocBaoCao>(@"
                        SELECT MaPhim AS Ma, TenPhim AS Ten
                        FROM dbo.Phim
                        ORDER BY TenPhim;").ToList(),

                    SoLieu = db.Database.SqlQuery<SoLieuDoanhThu>(@"
                        SELECT
                            COALESCE(SUM(CASE
                                WHEN t.TrangThaiThanhToan = 1
                                 AND t.XacNhanLuc >= @Tu AND t.XacNhanLuc < @Den
                                THEN t.SoTien ELSE 0 END), 0) AS TienDaThu,

                            COALESCE(SUM(CASE
                                WHEN t.TrangThaiThanhToan = 1
                                 AND t.DungXacNhanDon = 1
                                 AND d.TrangThaiDon = 1
                                 AND t.XacNhanLuc >= @Tu AND t.XacNhanLuc < @Den
                                THEN t.SoTien ELSE 0 END), 0) AS DoanhThuHopLe,

                            COALESCE(SUM(CASE
                                WHEN t.TrangThaiThanhToan = 1
                                 AND t.TrangThaiHoanTien = 1
                                 AND t.XacNhanLuc >= @Tu AND t.XacNhanLuc < @Den
                                THEN t.SoTien ELSE 0 END), 0) AS TienChoHoan,

                            COALESCE(SUM(CASE
                                WHEN t.TrangThaiHoanTien = 2
                                 AND t.HoanTienLuc >= @Tu AND t.HoanTienLuc < @Den
                                THEN t.SoTienHoanDaXacNhan ELSE 0 END), 0) AS TienDaHoan
                        FROM dbo.ThanhToan AS t
                        JOIN dbo.DonDatVe AS d ON d.MaDonDatVe = t.MaDonDatVe
                        JOIN dbo.SuatChieu AS sc ON sc.MaSuatChieu = d.MaSuatChieu
                        JOIN dbo.PhongChieu AS pc ON pc.MaPhong = sc.MaPhong
                        JOIN dbo.Rap AS r ON r.MaRap = pc.MaRap
                        JOIN dbo.Phim AS p ON p.MaPhim = sc.MaPhim
                        WHERE " + DieuKienLoc + @"
                          AND (
                              (t.XacNhanLuc >= @Tu AND t.XacNhanLuc < @Den)
                              OR (t.HoanTienLuc >= @Tu AND t.HoanTienLuc < @Den)
                          );",
                        ThamSoLoc(batDau, denLoaiTru, maRap, maPhim)
                    ).Single(),

                    CacSuat = db.Database.SqlQuery<SuatTrongBaoCao>(@"
                        SELECT sc.MaSuatChieu, sc.BatDauLuc, p.TenPhim, r.TenRap,
                               pc.TenPhong,
                               COUNT(sg.MaGhe) AS TongGhe,
                               SUM(CASE WHEN sg.TrangThai = 2
                                         AND d.TrangThaiDon = 1
                                        THEN 1 ELSE 0 END) AS GheDaBan
                        FROM dbo.SuatChieu AS sc
                        JOIN dbo.Phim AS p ON p.MaPhim = sc.MaPhim
                        JOIN dbo.PhongChieu AS pc ON pc.MaPhong = sc.MaPhong
                        JOIN dbo.Rap AS r ON r.MaRap = pc.MaRap
                        LEFT JOIN dbo.SuatChieuGhe AS sg
                            ON sg.MaSuatChieu = sc.MaSuatChieu
                        LEFT JOIN dbo.DonDatVe AS d
                            ON d.MaDonDatVe = sg.MaDonDatVe
                        WHERE " + DieuKienLoc + @"
                          AND sc.TrangThai = 1
                          AND sc.BatDauLuc >= @Tu AND sc.BatDauLuc < @Den
                        GROUP BY sc.MaSuatChieu, sc.BatDauLuc, p.TenPhim,
                                 r.TenRap, pc.TenPhong
                        ORDER BY sc.BatDauLuc, sc.MaSuatChieu;",
                        ThamSoLoc(batDau, denLoaiTru, maRap, maPhim)
                    ).ToList()
                };

                return View(model);
            }
        }

        private static object[] ThamSoLoc(DateTime tu, DateTime den,
            int? maRap, int? maPhim)
        {
            return new object[]
            {
                new SqlParameter("@Tu", SqlDbType.DateTime2) { Value = tu },
                new SqlParameter("@Den", SqlDbType.DateTime2) { Value = den },
                new SqlParameter("@Rap", SqlDbType.Int)
                {
                    Value = (object)maRap ?? DBNull.Value
                },
                new SqlParameter("@Phim", SqlDbType.Int)
                {
                    Value = (object)maPhim ?? DBNull.Value
                }
            };
        }
    }

    public class TrangQuanTriBaoCao
    {
        public DateTime TuNgay { get; set; }
        public DateTime DenNgay { get; set; }
        public int? MaRap { get; set; }
        public int? MaPhim { get; set; }
        public string ThongBao { get; set; }
        public List<BoLocBaoCao> DanhSachRap { get; set; }
        public List<BoLocBaoCao> DanhSachPhim { get; set; }
        public SoLieuDoanhThu SoLieu { get; set; }
        public List<SuatTrongBaoCao> CacSuat { get; set; }
    }

    public class BoLocBaoCao
    {
        public int Ma { get; set; }
        public string Ten { get; set; }
    }

    public class SoLieuDoanhThu
    {
        public decimal TienDaThu { get; set; }
        public decimal DoanhThuHopLe { get; set; }
        public decimal TienChoHoan { get; set; }
        public decimal TienDaHoan { get; set; }
    }

    public class SuatTrongBaoCao
    {
        public int MaSuatChieu { get; set; }
        public DateTime BatDauLuc { get; set; }
        public string TenPhim { get; set; }
        public string TenRap { get; set; }
        public string TenPhong { get; set; }
        public int TongGhe { get; set; }
        public int GheDaBan { get; set; }
    }
}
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
    public class QuanTriLichChieuController : Controller
    {
        private bool LaQuanTriVien(DatVeXemPhimEntities db)
        {
            return db.Database.SqlQuery<int>(@"
                SELECT COUNT(*)
                FROM dbo.TaiKhoan
                WHERE TenDangNhap = @Ten AND VaiTro = 3 AND TrangThai = 1;",
                new SqlParameter("@Ten", User.Identity.Name)
            ).Single() == 1;
        }

        [HttpGet]
        public ActionResult Index(int trang = 1)
        {
            using (var db = new DatVeXemPhimEntities())
            {
                if (!LaQuanTriVien(db))
                    return HttpNotFound();

                Response.Cache.SetNoStore();

                trang = Math.Max(1, trang);
                const int soDongMoiTrang = 20;
                var boQua = ((long)trang - 1) * soDongMoiTrang;

                var model = new TrangQuanTriLichChieu
                {
                    Phim = db.Database.SqlQuery<LuaChonQuanTri>(@"
                        SELECT MaPhim AS Ma, TenPhim AS Ten
                        FROM dbo.Phim
                        WHERE TrangThai = 1
                        ORDER BY TenPhim;").ToList(),

                    Phong = db.Database.SqlQuery<LuaChonQuanTri>(@"
                        SELECT pc.MaPhong AS Ma,
                               r.TenRap + N' · ' + pc.TenPhong AS Ten
                        FROM dbo.PhongChieu AS pc
                        JOIN dbo.Rap AS r ON r.MaRap = pc.MaRap
                        WHERE EXISTS (
                            SELECT 1 FROM dbo.Ghe AS g
                            WHERE g.MaPhong = pc.MaPhong
                        )
                        ORDER BY r.TenRap, pc.TenPhong;").ToList(),

                    Suat = db.Database.SqlQuery<DongSuatQuanTri>(@"
                        SELECT
                            sc.MaSuatChieu, p.TenPhim, r.TenRap, pc.TenPhong,
                            sc.BatDauLuc, sc.KetThucLuc,
                            sc.GiaVeThuong, sc.GiaVeVIP
                        FROM dbo.SuatChieu AS sc
                        JOIN dbo.Phim AS p ON p.MaPhim = sc.MaPhim
                        JOIN dbo.PhongChieu AS pc ON pc.MaPhong = sc.MaPhong
                        JOIN dbo.Rap AS r ON r.MaRap = pc.MaRap
                        WHERE sc.TrangThai = 1
                          AND sc.BatDauLuc > SYSDATETIME()
                        ORDER BY sc.BatDauLuc, sc.MaSuatChieu
                        OFFSET @BoQua ROWS FETCH NEXT @Lay ROWS ONLY;",
                        new SqlParameter("@BoQua", boQua),
                        new SqlParameter("@Lay", soDongMoiTrang + 1)).ToList(),
                    Trang = trang
                };
                model.CoTrangSau = model.Suat.Count > soDongMoiTrang;
                if (model.CoTrangSau)
                    model.Suat.RemoveAt(soDongMoiTrang);

                return View(model);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult ThemPhim(string tenPhim, string theLoai,
            int? thoiLuongPhut, string ngayKhoiChieu, string moTa,
            string daoDien, string dienVien, string linkTrailer, string anhPoster)
        {
            using (var db = new DatVeXemPhimEntities())
            {
                if (!LaQuanTriVien(db))
                    return HttpNotFound();

                tenPhim = (tenPhim ?? "").Trim();
                theLoai = (theLoai ?? "").Trim();
                moTa = (moTa ?? "").Trim();
                daoDien = (daoDien ?? "").Trim();
                dienVien = (dienVien ?? "").Trim();
                linkTrailer = (linkTrailer ?? "").Trim();
                anhPoster = (anhPoster ?? "").Trim();
                if (anhPoster.Length > 0 &&
                    (anhPoster.Length > 150 ||
                     !System.Text.RegularExpressions.Regex.IsMatch(anhPoster, @"\A[a-z0-9-]+\.jpg\z") ||
                     !System.IO.File.Exists(Server.MapPath("~/Content/Images/" + anhPoster))))
                {
                    return QuayLai("Tên poster phải là file .jpg có sẵn trong Content/Images.");
                }

                DateTime ngay;
                if (tenPhim.Length == 0 || tenPhim.Length > 150
                    || theLoai.Length == 0 || theLoai.Length > 150
                    || !thoiLuongPhut.HasValue
                    || thoiLuongPhut.Value < 1 || thoiLuongPhut.Value > 300
                    || moTa.Length > 1000 || daoDien.Length > 150
                    || dienVien.Length > 500 || linkTrailer.Length > 500
                    || !DateTime.TryParseExact(ngayKhoiChieu, "yyyy-MM-dd",
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out ngay))
                {
                    return QuayLai("Kiểm tra tên phim, thể loại, thời lượng và ngày khởi chiếu.");
                }

                Uri trailer;
                if (linkTrailer.Length > 0 &&
                    (!Uri.TryCreate(linkTrailer, UriKind.Absolute, out trailer)
                     || trailer.Scheme != Uri.UriSchemeHttps))
                {
                    return QuayLai("Link trailer phải bắt đầu bằng https://.");
                }

                db.Database.ExecuteSqlCommand(@"
                    INSERT dbo.Phim
                        (TenPhim, TheLoai, ThoiLuongPhut, NgayKhoiChieu,
                         MoTa, DaoDien, DienVien, LinkTrailer, TrangThai, AnhPoster)
                    VALUES
                        (@Ten, @TheLoai, @Phut, @Ngay,
                         NULLIF(@MoTa, N''), NULLIF(@DaoDien, N''),
                         NULLIF(@DienVien, N''), NULLIF(@Trailer, N''), 1, NULLIF(@Poster, N''));",
                    new SqlParameter("@Ten", tenPhim),
                    new SqlParameter("@TheLoai", theLoai),
                    new SqlParameter("@Phut", thoiLuongPhut.Value),
                    new SqlParameter("@Ngay", SqlDbType.Date) { Value = ngay },
                    new SqlParameter("@MoTa", moTa),
                    new SqlParameter("@DaoDien", daoDien),
                    new SqlParameter("@DienVien", dienVien),
                    new SqlParameter("@Trailer", linkTrailer),
                    new SqlParameter("@Poster", anhPoster));

                return QuayLai("Đã thêm phim. Bạn có thể chọn phim này để mở suất.");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult ThemSuat(int? maPhim, int? maPhong,
            string batDauLuc, int? giaVeThuong, int? giaVeVIP)
        {
            using (var db = new DatVeXemPhimEntities())
            {
                if (!LaQuanTriVien(db))
                    return HttpNotFound();

                DateTime batDau;
                if (!maPhim.HasValue || maPhim.Value <= 0
                    || !maPhong.HasValue || maPhong.Value <= 0
                    || !giaVeThuong.HasValue || giaVeThuong.Value <= 0
                    || !giaVeVIP.HasValue || giaVeVIP.Value <= 0
                    || !DateTime.TryParseExact(batDauLuc, "yyyy-MM-dd'T'HH:mm",
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out batDau))
                {
                    return QuayLai("Chọn phim, phòng, giờ chiếu và nhập hai mức giá hợp lệ.");
                }

                using (var giaoDich = db.Database.BeginTransaction())
                {
                    var ketQua = db.Database.SqlQuery<int>(@"
                        DECLARE @PhongHopLe int, @Phut int,
                                @KetThuc datetime2(0), @SuatMoi int;

                        -- Hai yêu cầu mở suất cùng phòng phải kiểm tra lần lượt.
                        SELECT @PhongHopLe = MaPhong
                        FROM dbo.PhongChieu WITH (UPDLOCK, HOLDLOCK)
                        WHERE MaPhong = @Phong;

                        IF @PhongHopLe IS NULL
                           OR NOT EXISTS (
                               SELECT 1 FROM dbo.Ghe WHERE MaPhong = @Phong
                           )
                        BEGIN
                            SELECT -1;
                            RETURN;
                        END;

                        SELECT @Phut = ThoiLuongPhut
                        FROM dbo.Phim
                        WHERE MaPhim = @Phim AND TrangThai = 1
                          AND NgayKhoiChieu <= CAST(@BatDau AS date);

                        IF @Phut IS NULL
                        BEGIN
                            SELECT -2;
                            RETURN;
                        END;

                        IF @BatDau <= SYSDATETIME()
                        BEGIN
                            SELECT -3;
                            RETURN;
                        END;

                        SET @KetThuc = DATEADD(minute, @Phut, @BatDau);

                        IF EXISTS (
                            SELECT 1
                            FROM dbo.SuatChieu
                            WHERE MaPhong = @Phong AND TrangThai = 1
                              AND BatDauLuc < @KetThuc
                              AND KetThucLuc > @BatDau
                        )
                        BEGIN
                            SELECT -4;
                            RETURN;
                        END;

                        INSERT dbo.SuatChieu
                            (MaPhim, MaPhong, BatDauLuc, KetThucLuc,
                             GiaVeThuong, GiaVeVIP, TrangThai)
                        VALUES
                            (@Phim, @Phong, @BatDau, @KetThuc,
                             @GiaThuong, @GiaVIP, 1);

                        SET @SuatMoi = CONVERT(int, SCOPE_IDENTITY());

                        INSERT dbo.SuatChieuGhe (MaSuatChieu, MaGhe, TrangThai)
                        SELECT @SuatMoi, MaGhe, 0
                        FROM dbo.Ghe
                        WHERE MaPhong = @Phong;

                        IF @@ROWCOUNT = 0
                        BEGIN
                            SELECT -1;
                            RETURN;
                        END;

                        SELECT @SuatMoi;",
                        new SqlParameter("@Phim", maPhim.Value),
                        new SqlParameter("@Phong", maPhong.Value),
                        new SqlParameter("@BatDau", SqlDbType.DateTime2)
                        {
                            Value = batDau
                        },
                        new SqlParameter("@GiaThuong", giaVeThuong.Value),
                        new SqlParameter("@GiaVIP", giaVeVIP.Value)
                    ).Single();

                    if (ketQua > 0)
                    {
                        giaoDich.Commit();
                        return QuayLai("Đã mở suất số " + ketQua
                            + " và tạo sơ đồ ghế cho suất.");
                    }

                    giaoDich.Rollback();

                    switch (ketQua)
                    {
                        case -1: return QuayLai("Phòng chiếu chưa có ghế hoặc không tồn tại.");
                        case -2: return QuayLai("Phim chưa mở bán hoặc giờ chiếu trước ngày khởi chiếu.");
                        case -3: return QuayLai("Giờ bắt đầu phải ở tương lai.");
                        default: return QuayLai("Khung giờ này trùng với một suất trong cùng phòng.");
                    }
                }
            }
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult CapNhatSuat(int id = 0, int? giaVeThuong = null,
            int? giaVeVIP = null, bool dongSuat = false, int trang = 1)
        {
            using (var db = new DatVeXemPhimEntities())
            {
                if (!LaQuanTriVien(db))
                    return HttpNotFound();

                if (!ModelState.IsValid || id <= 0)
                    return QuayLai("Mã suất chiếu không hợp lệ.", trang);

                if (!dongSuat &&
                    (!giaVeThuong.HasValue || giaVeThuong.Value <= 0 ||
                     !giaVeVIP.HasValue || giaVeVIP.Value <= 0))
                {
                    return QuayLai("Giá ghế thường và VIP phải lớn hơn 0.", trang);
                }

                using (var giaoDich = db.Database.BeginTransaction())
                {
                    var ketQua = db.Database.SqlQuery<int>(@"
                DECLARE @SuatHopLe int;

                SELECT @SuatHopLe = MaSuatChieu
                FROM dbo.SuatChieu WITH (UPDLOCK, HOLDLOCK)
                WHERE MaSuatChieu = @Suat
                  AND TrangThai = 1
                  AND BatDauLuc > SYSDATETIME();

                IF @SuatHopLe IS NULL
                BEGIN
                    SELECT 0;
                    RETURN;
                END;

                IF @DongSuat = 1
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM dbo.SuatChieuGhe WITH (UPDLOCK, HOLDLOCK)
                        WHERE MaSuatChieu = @Suat
                          AND (
                              TrangThai = 2
                              OR (TrangThai = 1
                                  AND HetHanGiuLuc > SYSDATETIME())
                          )
                    )
                    BEGIN
                        SELECT -1;
                        RETURN;
                    END;

                    UPDATE dbo.SuatChieu
                    SET TrangThai = 0
                    WHERE MaSuatChieu = @Suat;

                    SELECT 2;
                    RETURN;
                END;

                UPDATE dbo.SuatChieu
                SET GiaVeThuong = @GiaThuong, GiaVeVIP = @GiaVIP
                WHERE MaSuatChieu = @Suat;

                SELECT 1;",
                        new SqlParameter("@Suat", id),
                        new SqlParameter("@DongSuat", dongSuat),
                        new SqlParameter("@GiaThuong", giaVeThuong.GetValueOrDefault()),
                        new SqlParameter("@GiaVIP", giaVeVIP.GetValueOrDefault())
                    ).Single();

                    if (ketQua <= 0)
                    {
                        giaoDich.Rollback();

                        return QuayLai(ketQua == -1
                            ? "Suất còn ghế đang giữ hoặc đã bán, chưa thể đóng."
                            : "Suất đã đóng, đã bắt đầu hoặc không tồn tại.", trang);
                    }

                    giaoDich.Commit();

                    return QuayLai(ketQua == 2
                        ? "Đã đóng suất số " + id + "."
                        : "Đã cập nhật giá vé suất số " + id + ".", trang);
                }
            }
        }
        private ActionResult QuayLai(string thongBao, int trang = 1)
        {
            TempData["ThongBaoQuanTri"] = thongBao;
            return RedirectToAction("Index", new { trang = Math.Max(1, trang) });
        }
    }

    public class TrangQuanTriLichChieu
    {
        public List<LuaChonQuanTri> Phim { get; set; }
        public List<LuaChonQuanTri> Phong { get; set; }
        public List<DongSuatQuanTri> Suat { get; set; }
        public int Trang { get; set; }
        public bool CoTrangSau { get; set; }
    }

    public class LuaChonQuanTri
    {
        public int Ma { get; set; }
        public string Ten { get; set; }
    }

    public class DongSuatQuanTri
    {
        public int MaSuatChieu { get; set; }
        public string TenPhim { get; set; }
        public string TenRap { get; set; }
        public string TenPhong { get; set; }
        public DateTime BatDauLuc { get; set; }
        public DateTime KetThucLuc { get; set; }
        public decimal GiaVeThuong { get; set; }
        public decimal GiaVeVIP { get; set; }
    }
}
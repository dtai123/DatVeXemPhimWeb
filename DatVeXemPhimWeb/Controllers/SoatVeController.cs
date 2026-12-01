using System.Data;
using System.Data.SqlClient;
using System.Linq;
using System.Web.Mvc;
using DatVeXemPhimWeb.Models;

namespace DatVeXemPhimWeb.Controllers
{
    [Authorize]
    public class SoatVeController : Controller
    {
        private const string SqlTimNhanVien = @"
            SELECT MaTaiKhoan
            FROM dbo.TaiKhoan
            WHERE TenDangNhap = @TenDangNhap
              AND VaiTro = 2
              AND TrangThai = 1
              AND MaRap IS NOT NULL;";

        [HttpGet]
        public ActionResult Index()
        {
            Response.Cache.SetNoStore();

            using (var db = new DatVeXemPhimEntities())
            {
                var maNhanVien = db.Database.SqlQuery<int>(
                    SqlTimNhanVien,
                    new SqlParameter("@TenDangNhap", User.Identity.Name)
                ).SingleOrDefault();

                if (maNhanVien == 0)
                    return HttpNotFound();

                return View();
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult TraCuu(string maTraCuu)
        {
            Response.Cache.SetNoStore();

            using (var db = new DatVeXemPhimEntities())
            {
                var maNhanVien = db.Database.SqlQuery<int>(
                    SqlTimNhanVien,
                    new SqlParameter("@TenDangNhap", User.Identity.Name)
                ).SingleOrDefault();

                if (maNhanVien == 0)
                    return HttpNotFound();

                maTraCuu = (maTraCuu ?? "").Trim();
                if (maTraCuu.Length == 0 || maTraCuu.Length > 100)
                    return QuayLai("Bạn hãy nhập mã đọc được từ QR trên vé.");

                var ve = db.Database.SqlQuery<VeTraCuuSoat>(@"
                    SELECT ct.MaTraCuu, d.MaDonDatVe, p.TenPhim,
                           r.TenRap, pc.TenPhong, g.HangGhe, g.SoGhe,
                           sc.BatDauLuc, sc.KetThucLuc, ct.SoatLuc,
                           CASE
                               WHEN d.TrangThaiDon = 2 THEN 2
                               WHEN d.TrangThaiDon <> 1 THEN 3
                               WHEN ct.SoatLuc IS NOT NULL THEN 1
                               WHEN sc.KetThucLuc <= SYSDATETIME() THEN 4
                               ELSE 0
                           END AS TrangThai
                    FROM dbo.ChiTietDatGhe AS ct
                    JOIN dbo.DonDatVe AS d ON d.MaDonDatVe = ct.MaDonDatVe
                    JOIN dbo.SuatChieu AS sc ON sc.MaSuatChieu = d.MaSuatChieu
                    JOIN dbo.Phim AS p ON p.MaPhim = sc.MaPhim
                    JOIN dbo.PhongChieu AS pc ON pc.MaPhong = sc.MaPhong
                    JOIN dbo.Rap AS r ON r.MaRap = pc.MaRap
                    JOIN dbo.Ghe AS g ON g.MaGhe = ct.MaGhe
                    JOIN dbo.TaiKhoan AS nv
                      ON nv.MaTaiKhoan = @NhanVien AND nv.MaRap = pc.MaRap
                     AND nv.VaiTro = 2 AND nv.TrangThai = 1
                    WHERE ct.MaTraCuu = @MaTraCuu
                      AND ct.PhatHanhLuc IS NOT NULL;",
                    new SqlParameter("@NhanVien", maNhanVien),
                    new SqlParameter("@MaTraCuu", SqlDbType.NVarChar, 100)
                    {
                        Value = maTraCuu
                    }
                ).SingleOrDefault();

                if (ve == null)
                    return QuayLai("Không tìm thấy vé đã phát hành thuộc rạp được phân công.");

                return View("Index", ve);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult XacNhan(string maTraCuu)
        {
            maTraCuu = (maTraCuu ?? "").Trim();

            if (maTraCuu.Length == 0 || maTraCuu.Length > 100)
                return QuayLai("Bạn hãy nhập mã đọc được từ QR trên vé.");

            using (var db = new DatVeXemPhimEntities())
            using (var giaoDich = db.Database.BeginTransaction())
            {
                var ketQua = db.Database.SqlQuery<int>(@"
                    DECLARE @NhanVien int, @RapNhanVien int,
                            @Don int, @ChiTiet int, @Suat int,
                            @RapSuat int, @TrangThaiDon tinyint,
                            @KetThucLuc datetime2, @BayGio datetime2;

                    SELECT @NhanVien = MaTaiKhoan, @RapNhanVien = MaRap
                    FROM dbo.TaiKhoan
                    WHERE TenDangNhap = @TenDangNhap
                      AND VaiTro = 2
                      AND TrangThai = 1
                      AND MaRap IS NOT NULL;

                    IF @NhanVien IS NULL
                    BEGIN
                        SELECT 1;
                        RETURN;
                    END;

                    SELECT @Don = MaDonDatVe, @ChiTiet = MaChiTietDatGhe
                    FROM dbo.ChiTietDatGhe
                    WHERE MaTraCuu = @MaTraCuu
                      AND PhatHanhLuc IS NOT NULL;

                    IF @Don IS NULL
                    BEGIN
                        SELECT 2;
                        RETURN;
                    END;

                    -- Khóa đơn trước khi soát, cùng thứ tự với chức năng hủy.
                    SELECT @Suat = MaSuatChieu,
                           @TrangThaiDon = TrangThaiDon
                    FROM dbo.DonDatVe WITH (UPDLOCK, HOLDLOCK)
                    WHERE MaDonDatVe = @Don;

                    SELECT @RapSuat = pc.MaRap,
                           @KetThucLuc = sc.KetThucLuc
                    FROM dbo.SuatChieu AS sc
                    JOIN dbo.PhongChieu AS pc ON pc.MaPhong = sc.MaPhong
                    WHERE sc.MaSuatChieu = @Suat;

                    IF @RapSuat IS NULL OR @RapSuat <> @RapNhanVien
                    BEGIN
                        SELECT 3;
                        RETURN;
                    END;

                    IF @TrangThaiDon <> 1
                    BEGIN
                        SELECT 4;
                        RETURN;
                    END;

                    SET @BayGio = SYSDATETIME();

                    IF @KetThucLuc <= @BayGio
                    BEGIN
                        SELECT 5;
                        RETURN;
                    END;

                    UPDATE dbo.ChiTietDatGhe
                    SET SoatLuc = @BayGio,
                        MaNhanVienSoat = @NhanVien
                    WHERE MaChiTietDatGhe = @ChiTiet
                      AND MaDonDatVe = @Don
                      AND MaTraCuu = @MaTraCuu
                      AND PhatHanhLuc IS NOT NULL
                      AND SoatLuc IS NULL;

                    IF @@ROWCOUNT = 1
                        SELECT 0;
                    ELSE IF EXISTS (
                        SELECT 1
                        FROM dbo.ChiTietDatGhe
                        WHERE MaChiTietDatGhe = @ChiTiet
                          AND SoatLuc IS NOT NULL
                    )
                        SELECT 6;
                    ELSE
                        SELECT 2;",
                    new SqlParameter("@TenDangNhap", User.Identity.Name),
                    new SqlParameter("@MaTraCuu", SqlDbType.NVarChar, 100)
                    {
                        Value = maTraCuu
                    }
                ).Single();

                if (ketQua == 0)
                {
                    giaoDich.Commit();
                    return QuayLai("Soát vé thành công. Vé đã được ghi nhận sử dụng.", true);
                }

                giaoDich.Rollback();

                switch (ketQua)
                {
                    case 1:
                        return HttpNotFound();
                    case 2:
                        return QuayLai("Không tìm thấy mã vé đã phát hành.");
                    case 3:
                        return QuayLai("Vé không thuộc rạp được phân công.");
                    case 4:
                        return QuayLai("Vé không còn hiệu lực hoặc đơn chưa thanh toán.");
                    case 5:
                        return QuayLai("Suất chiếu đã kết thúc.");
                    case 6:
                        return QuayLai("Vé đã được soát trước đó.");
                    default:
                        return QuayLai("Chưa thể soát vé. Bạn hãy thử lại.");
                }
            }
        }

        private ActionResult QuayLai(string thongBao, bool thanhCong = false)
        {
            TempData["ThongBaoSoatVe"] = thongBao;
            TempData["SoatVeThanhCong"] = thanhCong;
            return RedirectToAction("Index");
        }
    }

    public class VeTraCuuSoat
    {
        public string MaTraCuu { get; set; }
        public int MaDonDatVe { get; set; }
        public string TenPhim { get; set; }
        public string TenRap { get; set; }
        public string TenPhong { get; set; }
        public string HangGhe { get; set; }
        public int SoGhe { get; set; }
        public System.DateTime BatDauLuc { get; set; }
        public System.DateTime KetThucLuc { get; set; }
        public System.DateTime? SoatLuc { get; set; }
        public int TrangThai { get; set; }
    }
}

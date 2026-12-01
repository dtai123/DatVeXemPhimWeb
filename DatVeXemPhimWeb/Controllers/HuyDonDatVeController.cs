using System;
using System.Data.SqlClient;
using System.Linq;
using System.Web.Mvc;
using DatVeXemPhimWeb.Models;

namespace DatVeXemPhimWeb.Controllers
{
    public class HuyDonDatVeController : KhachHangController
    {
        [HttpGet]
        public ActionResult Index(int id = 0)
        {
            if (!User.Identity.IsAuthenticated)
                return RedirectToAction("Index", "TaiKhoan");

            var maKhachHang = LayMaKhachHang();

            if (id <= 0 || maKhachHang == 0)
                return HttpNotFound();

            Response.Cache.SetNoStore();

            using (var db = new DatVeXemPhimEntities())
            {
                var don = db.Database.SqlQuery<DonCanHuy>(@"
                    SELECT d.MaDonDatVe, p.TenPhim, sc.BatDauLuc,
                           d.TongTien,
                           CAST(CASE
                               WHEN d.TrangThaiDon = 1
                                AND sc.BatDauLuc >= DATEADD(minute, 60, SYSDATETIME())
                                AND EXISTS (
                                    SELECT 1 FROM dbo.ChiTietDatGhe
                                    WHERE MaDonDatVe = d.MaDonDatVe
                                )
                                AND NOT EXISTS (
                                    SELECT 1 FROM dbo.ChiTietDatGhe
                                    WHERE MaDonDatVe = d.MaDonDatVe
                                      AND SoatLuc IS NOT NULL
                                )
                                AND EXISTS (
                                    SELECT 1 FROM dbo.ThanhToan
                                    WHERE MaDonDatVe = d.MaDonDatVe
                                      AND TrangThaiThanhToan = 1
                                      AND DungXacNhanDon = 1
                                      AND TrangThaiHoanTien = 0
                                )
                               THEN 1 ELSE 0
                           END AS bit) AS CoTheHuy
                    FROM dbo.DonDatVe AS d
                    JOIN dbo.SuatChieu AS sc
                        ON sc.MaSuatChieu = d.MaSuatChieu
                    JOIN dbo.Phim AS p ON p.MaPhim = sc.MaPhim
                    WHERE d.MaDonDatVe = @Don
                      AND d.MaTaiKhoan = @Khach;",
                    new SqlParameter("@Don", id),
                    new SqlParameter("@Khach", maKhachHang)
                ).SingleOrDefault();

                if (don == null)
                    return HttpNotFound();

                return View(don);
            }
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult HuyLuotGiu(int id = 0)
        {
            if (!User.Identity.IsAuthenticated)
                return RedirectToAction("Index", "TaiKhoan");

            var maKhachHang = LayMaKhachHang();

            if (id <= 0 || maKhachHang == 0)
                return HttpNotFound();

            using (var db = new DatVeXemPhimEntities())
            using (var giaoDich = db.Database.BeginTransaction())
            {
                var ketQua = db.Database.SqlQuery<int>(@"
            DECLARE @Suat int, @TrangThai tinyint;
            DECLARE @BayGio datetime2;

            SELECT @Suat = MaSuatChieu, @TrangThai = TrangThaiDon
            FROM dbo.DonDatVe WITH (UPDLOCK, HOLDLOCK)
            WHERE MaDonDatVe = @Don AND MaTaiKhoan = @Khach;

            IF @Suat IS NULL
            BEGIN
                SELECT 1;
                RETURN;
            END;

            IF @TrangThai <> 0
            BEGIN
                SELECT 2;
                RETURN;
            END;

            SET @BayGio = SYSDATETIME();

            IF NOT EXISTS (
                SELECT 1
                FROM dbo.SuatChieuGhe WITH (UPDLOCK, HOLDLOCK)
                WHERE MaSuatChieu = @Suat
                  AND MaDonDatVe = @Don
                  AND TrangThai = 1
                  AND HetHanGiuLuc > @BayGio
            )
            BEGIN
                SELECT 3;
                RETURN;
            END;

            UPDATE dbo.SuatChieuGhe
            SET TrangThai = 0,
                MaDonDatVe = NULL,
                HetHanGiuLuc = NULL
            WHERE MaSuatChieu = @Suat
              AND MaDonDatVe = @Don
              AND TrangThai = 1;

            UPDATE dbo.DonDatVe
            SET TrangThaiDon = 2,
                HuyLuc = @BayGio
            WHERE MaDonDatVe = @Don;

            SELECT 0;",
                    new SqlParameter("@Don", id),
                    new SqlParameter("@Khach", maKhachHang)
                ).Single();

                if (ketQua == 0)
                {
                    giaoDich.Commit();
                    TempData["ThongBaoKetQuaThanhToan"] =
                        "Đã hủy lượt giữ. Ghế đã được mở lại.";
                }
                else
                {
                    giaoDich.Rollback();

                    if (ketQua == 1)
                        return HttpNotFound();

                    TempData["ThongBaoKetQuaThanhToan"] = ketQua == 2
                        ? "Đơn không còn ở trạng thái chờ thanh toán."
                        : "Lượt giữ ghế đã hết hạn.";
                }
            }

            return RedirectToAction("XacNhan", "SoDoGhe", new { id = id });
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult XacNhanHuy(int id = 0)
        {
            if (!User.Identity.IsAuthenticated)
                return RedirectToAction("Index", "TaiKhoan");

            var maKhachHang = LayMaKhachHang();

            if (id <= 0 || maKhachHang == 0)
                return HttpNotFound();

            using (var db = new DatVeXemPhimEntities())
            using (var giaoDich = db.Database.BeginTransaction())
            {
                var ketQua = db.Database.SqlQuery<int>(@"
                    DECLARE @TrangThaiDon tinyint, @MaSuatChieu int;
                    DECLARE @GioChieu datetime2, @BayGio datetime2;

                    SELECT @TrangThaiDon = TrangThaiDon,
                           @MaSuatChieu = MaSuatChieu
                    FROM dbo.DonDatVe WITH (UPDLOCK, HOLDLOCK)
                    WHERE MaDonDatVe = @Don AND MaTaiKhoan = @Khach;

                    IF @MaSuatChieu IS NULL
                    BEGIN
                        SELECT 1;
                        RETURN;
                    END;

                    IF @TrangThaiDon <> 1
                    BEGIN
                        SELECT 2;
                        RETURN;
                    END;

                    SELECT @GioChieu = BatDauLuc
                    FROM dbo.SuatChieu WITH (HOLDLOCK)
                    WHERE MaSuatChieu = @MaSuatChieu;

                    SET @BayGio = SYSDATETIME();

                    IF @GioChieu < DATEADD(minute, 60, @BayGio)
                    BEGIN
                        SELECT 3;
                        RETURN;
                    END;

                    IF NOT EXISTS (
                        SELECT 1 FROM dbo.ChiTietDatGhe
                        WHERE MaDonDatVe = @Don
                    )
                    BEGIN
                        SELECT 5;
                        RETURN;
                    END;

                    IF EXISTS (
                        SELECT 1 FROM dbo.ChiTietDatGhe WITH (UPDLOCK, HOLDLOCK)
                        WHERE MaDonDatVe = @Don AND SoatLuc IS NOT NULL
                    )
                    BEGIN
                        SELECT 4;
                        RETURN;
                    END;

                    UPDATE dbo.ThanhToan
                    SET TrangThaiHoanTien = 1
                    WHERE MaDonDatVe = @Don
                      AND TrangThaiThanhToan = 1
                      AND DungXacNhanDon = 1
                      AND TrangThaiHoanTien = 0;

                    IF @@ROWCOUNT <> 1
                    BEGIN
                        SELECT 5;
                        RETURN;
                    END;

                    UPDATE dbo.SuatChieuGhe
                    SET TrangThai = 0,
                        MaDonDatVe = NULL,
                        HetHanGiuLuc = NULL
                    WHERE MaSuatChieu = @MaSuatChieu
                      AND MaDonDatVe = @Don
                      AND TrangThai = 2;

                    UPDATE dbo.DonDatVe
                    SET TrangThaiDon = 2, HuyLuc = @BayGio
                    WHERE MaDonDatVe = @Don;

                    SELECT 0;",
                    new SqlParameter("@Don", id),
                    new SqlParameter("@Khach", maKhachHang)
                ).Single();

                if (ketQua == 0)
                {
                    giaoDich.Commit();
                    TempData["ThongBaoHuyDon"] =
                        "Đã hủy đơn và mở lại ghế. Giao dịch đang chờ hoàn tiền.";
                }
                else
                {
                    giaoDich.Rollback();

                    if (ketQua == 1)
                        return HttpNotFound();

                    switch (ketQua)
                    {
                        case 2:
                            TempData["ThongBaoHuyDon"] =
                                "Chỉ đơn đang ở trạng thái đã thanh toán mới được hủy ở đây.";
                            break;
                        case 3:
                            TempData["ThongBaoHuyDon"] =
                                "Chỉ được hủy khi còn ít nhất 60 phút trước giờ chiếu.";
                            break;
                        case 4:
                            TempData["ThongBaoHuyDon"] =
                                "Đơn có vé đã được soát nên không thể hủy.";
                            break;
                        default:
                            TempData["ThongBaoHuyDon"] =
                                "Chưa đủ dữ liệu vé hoặc giao dịch để hủy đơn.";
                            break;
                    }
                }
            }

            return RedirectToAction("Index", new { id = id });
        }
    }

    public class DonCanHuy
    {
        public int MaDonDatVe { get; set; }
        public string TenPhim { get; set; }
        public DateTime BatDauLuc { get; set; }
        public decimal TongTien { get; set; }
        public bool CoTheHuy { get; set; }
    }
}
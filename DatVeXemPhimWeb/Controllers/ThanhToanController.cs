using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Mvc;
using DatVeXemPhimWeb.Models;

namespace DatVeXemPhimWeb.Controllers
{
    public class ThanhToanController : KhachHangController
    {

        [HttpGet]
        public ActionResult Index(int? id)
        {
            if (!id.HasValue || id.Value <= 0)
            {
                TempData["ThongBaoDatVeNhanh"] = "Bạn hãy chọn suất chiếu và giữ ghế trước khi thanh toán.";
                return Redirect(Url.Action("Index", "Home") + "#dat-ve-nhanh-title");
            }

            if (!DuocMoDon(id.Value))
                return HttpNotFound();

            Response.Cache.SetNoStore();
            using (var db = new DatVeXemPhimEntities())
            {
                var don = db.Database.SqlQuery<TomTatThanhToan>(@"
                    SELECT d.MaDonDatVe, d.TrangThaiDon, d.TongTien,
                           COALESCE(ve.TienVe, 0) AS TienVe,
                           COALESCE(combo.TienCombo, 0) AS TienCombo,
                           CASE WHEN d.TrangThaiDon = 0
                                THEN COALESCE(ve.GiayConLai, 0)
                                ELSE 0 END AS GiayConLai
                    FROM dbo.DonDatVe AS d
                    OUTER APPLY (
                        SELECT SUM(ct.DonGiaLucDat) AS TienVe,
                               MIN(CASE WHEN sg.MaDonDatVe = @Don
                                         AND sg.TrangThai = 1
                                         AND sg.HetHanGiuLuc > SYSDATETIME()
                                        THEN DATEDIFF(second, SYSDATETIME(), sg.HetHanGiuLuc)
                                        ELSE 0 END) AS GiayConLai
                        FROM dbo.ChiTietDatGhe AS ct
                        LEFT JOIN dbo.SuatChieuGhe AS sg
                            ON sg.MaSuatChieu = d.MaSuatChieu AND sg.MaGhe = ct.MaGhe
                        WHERE ct.MaDonDatVe = d.MaDonDatVe
                    ) AS ve
                    OUTER APPLY (
                        SELECT SUM(ct.SoLuong * ct.DonGiaLucDat) AS TienCombo
                        FROM dbo.ChiTietCombo AS ct
                        WHERE ct.MaDonDatVe = d.MaDonDatVe
                    ) AS combo
                    WHERE d.MaDonDatVe = @Don;",
                    new SqlParameter("@Don", id.Value)).SingleOrDefault();

                if (don == null)
                    return HttpNotFound();

                if (don.TrangThaiDon != 0)
                    return RedirectToAction("XacNhan", "SoDoGhe", new { id = id.Value });

                return View(don);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult BatDau(int id)
        {
            if (!DuocMoDon(id))
                return HttpNotFound();

            var tmnCode = ConfigurationManager.AppSettings["VnpayTmnCode"];
            var hashSecret = ConfigurationManager.AppSettings["VnpayHashSecret"];
            var paymentUrl = ConfigurationManager.AppSettings["VnpayUrl"];

            if (string.IsNullOrWhiteSpace(tmnCode)
                || string.IsNullOrWhiteSpace(hashSecret)
                || string.IsNullOrWhiteSpace(paymentUrl)
                || tmnCode.StartsWith("DIEN_", StringComparison.Ordinal)
                || hashSecret.StartsWith("DIEN_", StringComparison.Ordinal))
            {
                return BaoLoi(id, "Bạn chưa điền cấu hình VNPAY Sandbox trong Web.config.");
            }

            var maThamChieu = Guid.NewGuid().ToString("N");
            string urlChuyenDen;

            using (var db = new DatVeXemPhimEntities())
            using (var giaoDich = db.Database.BeginTransaction())
            {
                // Khóa đơn trong lúc kiểm tra tổng tiền và tạo lần thanh toán.
                var tongTien = db.Database.SqlQuery<decimal>(@"
                    SELECT TongTien
                    FROM dbo.DonDatVe WITH (UPDLOCK, HOLDLOCK)
                    WHERE MaDonDatVe = @Don AND TrangThaiDon = 0;",
                    new SqlParameter("@Don", id)).SingleOrDefault();

                if (tongTien <= 0 || tongTien != decimal.Truncate(tongTien))
                    return BaoLoi(id, "Đơn không còn chờ thanh toán hoặc số tiền không hợp lệ.");

                var thoiGian = db.Database.SqlQuery<MocThanhToan>(@"
                    SELECT
                        SYSDATETIME() AS BayGio,
                        MIN(CASE
                            WHEN sg.MaDonDatVe = d.MaDonDatVe
                             AND sg.TrangThai = 1
                             AND sg.HetHanGiuLuc > SYSDATETIME()
                            THEN sg.HetHanGiuLuc
                        END) AS HetHan,
                        COUNT(*) AS SoGheTrongDon,
                        COUNT(CASE
                            WHEN sg.MaDonDatVe = d.MaDonDatVe
                             AND sg.TrangThai = 1
                             AND sg.HetHanGiuLuc > SYSDATETIME()
                            THEN 1
                        END) AS SoGheConGiu
                    FROM dbo.DonDatVe AS d
                    JOIN dbo.ChiTietDatGhe AS ct
                        ON ct.MaDonDatVe = d.MaDonDatVe
                    LEFT JOIN dbo.SuatChieuGhe AS sg
                        ON sg.MaSuatChieu = d.MaSuatChieu
                       AND sg.MaGhe = ct.MaGhe
                    WHERE d.MaDonDatVe = @Don;",
                    new SqlParameter("@Don", id)).Single();

                if (thoiGian.SoGheTrongDon == 0
                    || thoiGian.SoGheTrongDon != thoiGian.SoGheConGiu
                    || !thoiGian.HetHan.HasValue
                    || thoiGian.HetHan.Value <= thoiGian.BayGio)
                {
                    return BaoLoi(id, "Lượt giữ ghế đã hết hiệu lực. Bạn hãy chọn ghế lại.");
                }

                var dangCho = db.Database.SqlQuery<int>(@"
                    SELECT COUNT(*)
                    FROM dbo.ThanhToan
                    WHERE MaDonDatVe = @Don AND TrangThaiThanhToan = 0;",
                    new SqlParameter("@Don", id)).Single();

                if (dangCho > 0)
                    return BaoLoi(id, "Đơn này đã có giao dịch đang chờ kết quả. Nếu đã trả tiền, hãy kiểm tra lịch sử đặt vé trước khi tạo đơn mới.");

                var soTien = new SqlParameter("@SoTien", SqlDbType.Decimal)
                {
                    Precision = 18,
                    Scale = 2,
                    Value = tongTien
                };

                db.Database.ExecuteSqlCommand(@"
                    INSERT dbo.ThanhToan
                        (MaDonDatVe, MaThamChieu, SoTien, TrangThaiThanhToan)
                    VALUES (@Don, @ThamChieu, @SoTien, 0);",
                    new SqlParameter("@Don", id),
                    new SqlParameter("@ThamChieu", maThamChieu),
                    soTien);

                var returnUrl = Url.Action(
                    "QuayVe", "ThanhToan", null, Request.Url.Scheme);

                var thamSo = new SortedDictionary<string, string>(StringComparer.Ordinal)
                {
                    { "vnp_Version", "2.1.0" },
                    { "vnp_Command", "pay" },
                    { "vnp_TmnCode", tmnCode },
                    { "vnp_Amount", (tongTien * 100m).ToString("0", CultureInfo.InvariantCulture) },
                    { "vnp_CurrCode", "VND" },
                    { "vnp_TxnRef", maThamChieu },
                    { "vnp_OrderInfo", "Thanh toan don ve " + id },
                    { "vnp_OrderType", "other" },
                    { "vnp_Locale", "vn" },
                    { "vnp_ReturnUrl", returnUrl },
                    { "vnp_IpAddr", "127.0.0.1" },
                    { "vnp_CreateDate", thoiGian.BayGio.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) },
                    { "vnp_ExpireDate", thoiGian.HetHan.Value.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) }
                };

                var query = string.Join("&", thamSo.Select(x =>
                    WebUtility.UrlEncode(x.Key) + "=" + WebUtility.UrlEncode(x.Value)));

                string chuKy;
                using (var hmac = new HMACSHA512(Encoding.UTF8.GetBytes(hashSecret)))
                {
                    var bytes = hmac.ComputeHash(Encoding.UTF8.GetBytes(query));
                    chuKy = BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
                }

                urlChuyenDen = paymentUrl + "?" + query + "&vnp_SecureHash=" + chuKy;
                giaoDich.Commit();
            }

            return Redirect(urlChuyenDen);
        }

        [HttpGet]
        public ActionResult QuayVe()
        {
            Response.Cache.SetNoStore();

            var maKhachHang = LayMaKhachHang();
            if (maKhachHang == 0)
                return RedirectToAction("Index", "TaiKhoan");

            var maThamChieu = Request.QueryString["vnp_TxnRef"];
            if (string.IsNullOrWhiteSpace(maThamChieu) || maThamChieu.Length > 100)
                return RedirectToAction("Index", "SoDoGhe");

            using (var db = new DatVeXemPhimEntities())
            {
                var ketQua = db.Database.SqlQuery<KetQuaQuayVe>(@"
            SELECT d.MaDonDatVe,
                   CASE
                       WHEN t.TrangThaiThanhToan = 1
                        AND t.DungXacNhanDon = 1 THEN 1
                       WHEN t.TrangThaiThanhToan = 1
                        AND t.TrangThaiHoanTien = 1 THEN 2
                       WHEN t.TrangThaiThanhToan = 2 THEN 3
                       ELSE 0
                   END AS TrangThai
            FROM dbo.ThanhToan AS t
            JOIN dbo.DonDatVe AS d ON d.MaDonDatVe = t.MaDonDatVe
            WHERE t.MaThamChieu = @ThamChieu
              AND d.MaTaiKhoan = @Khach;",
                    new SqlParameter("@ThamChieu", maThamChieu),
                    new SqlParameter("@Khach", maKhachHang)
                ).SingleOrDefault();

                if (ketQua == null)
                    return HttpNotFound();

                if (ketQua.TrangThai == 0)
                    TempData["ThongBaoKetQuaThanhToan"] =
                        "Đang chờ máy chủ VNPAY xác nhận. Hãy tải lại sau vài giây và kiểm tra Vé điện tử hoặc Lịch sử đặt vé.";
                else if (ketQua.TrangThai == 2)
                    TempData["ThongBaoKetQuaThanhToan"] =
                        "Đã ghi nhận giao dịch thử nghiệm. Đơn đang chờ xử lý hoàn tiền.";
                else if (ketQua.TrangThai == 3)
                    TempData["ThongBaoKetQuaThanhToan"] =
                        "Giao dịch không thành công. Bạn có thể thử lại nếu ghế còn được giữ.";

                return RedirectToAction("XacNhan", "SoDoGhe",
                    new { id = ketQua.MaDonDatVe });
            }
        }

        public class KetQuaQuayVe
        {
            public int MaDonDatVe { get; set; }
            public int TrangThai { get; set; }
        }

        [HttpGet]
        [AllowAnonymous]
        public ActionResult Ipn()
        {
            return XuLyKetQuaVnpay();
        }

        private ActionResult XuLyKetQuaVnpay()
        {
            Response.Cache.SetNoStore();

            var secret = ConfigurationManager.AppSettings["VnpayHashSecret"];
            var terminal = ConfigurationManager.AppSettings["VnpayTmnCode"];

            if (string.IsNullOrWhiteSpace(secret) ||
                string.IsNullOrWhiteSpace(terminal) ||
                secret.StartsWith("DIEN_", StringComparison.Ordinal))
            {
                return TraIpn("99", "Sandbox configuration is missing");
            }

            var query = Request.QueryString;
            var chuKyNhan = query["vnp_SecureHash"];
            var thamSo = new SortedDictionary<string, string>(StringComparer.Ordinal);

            foreach (var key in query.AllKeys)
            {
                if (key == null || !key.StartsWith("vnp_", StringComparison.Ordinal))
                    continue;

                var values = query.GetValues(key);
                if (values == null || values.Length != 1)
                    return TraIpn("97", "Invalid signature");

                if (key != "vnp_SecureHash" && key != "vnp_SecureHashType" &&
                    !string.IsNullOrEmpty(values[0]))
                {
                    thamSo.Add(key, values[0]);
                }
            }

            if (string.IsNullOrEmpty(chuKyNhan) ||
                !string.Equals(query["vnp_TmnCode"], terminal, StringComparison.Ordinal))
            {
                return TraIpn("97", "Invalid signature");
            }

            var duLieuKy = string.Join("&", thamSo.Select(x =>
                WebUtility.UrlEncode(x.Key) + "=" + WebUtility.UrlEncode(x.Value)));

            string chuKyTinh;
            using (var hmac = new HMACSHA512(Encoding.UTF8.GetBytes(secret)))
            {
                var bytes = hmac.ComputeHash(Encoding.UTF8.GetBytes(duLieuKy));
                chuKyTinh = BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
            }

            if (!ChuKyKhop(chuKyTinh, chuKyNhan))
                return TraIpn("97", "Invalid signature");

            var maThamChieu = query["vnp_TxnRef"];
            var maGiaoDichCong = query["vnp_TransactionNo"];
            var maPhanHoi = query["vnp_ResponseCode"];
            var trangThai = query["vnp_TransactionStatus"];

            if (string.IsNullOrWhiteSpace(maThamChieu) || maThamChieu.Length > 100)
                return TraIpn("01", "Order not found");

            long soTienNhan;
            if (!long.TryParse(query["vnp_Amount"], NumberStyles.None,
                CultureInfo.InvariantCulture, out soTienNhan) || soTienNhan <= 0)
            {
                return TraIpn("04", "Invalid amount");
            }

            var thanhCong = maPhanHoi == "00" && trangThai == "00";

            if (string.IsNullOrWhiteSpace(maPhanHoi) ||
                string.IsNullOrWhiteSpace(trangThai) ||
                (thanhCong && string.IsNullOrWhiteSpace(maGiaoDichCong)) ||
                (maGiaoDichCong != null && maGiaoDichCong.Length > 100))
            {
                return TraIpn("99", "Invalid transaction data");
            }

            try
            {
                using (var db = new DatVeXemPhimEntities())
                using (var giaoDich = db.Database.BeginTransaction())
                {
                    var ketQua = db.Database.SqlQuery<string>(@"
                DECLARE @Don int, @Suat int, @ThanhToan int,
                        @TrangThaiDon tinyint, @TrangThaiTT tinyint,
                        @TongDon decimal(18,2), @TienTT decimal(18,2),
                        @SoGhe int, @SoGheConGiu int,
                        @CapVe bit = 0;

                SELECT @Don = MaDonDatVe
                FROM dbo.ThanhToan
                WHERE MaThamChieu = @ThamChieu;

                IF @Don IS NULL
                BEGIN
                    SELECT N'01';
                    RETURN;
                END;

                SELECT @Suat = MaSuatChieu, @TrangThaiDon = TrangThaiDon,
                       @TongDon = TongTien
                FROM dbo.DonDatVe WITH (UPDLOCK, HOLDLOCK)
                WHERE MaDonDatVe = @Don;

                SELECT @ThanhToan = MaThanhToan,
                       @TrangThaiTT = TrangThaiThanhToan, @TienTT = SoTien
                FROM dbo.ThanhToan WITH (UPDLOCK, HOLDLOCK)
                WHERE MaThamChieu = @ThamChieu AND MaDonDatVe = @Don;

                IF @ThanhToan IS NULL OR @Suat IS NULL
                BEGIN
                    SELECT N'01';
                    RETURN;
                END;

                IF @TienTT * 100 <> @SoTienNhan
                BEGIN
                    SELECT N'04';
                    RETURN;
                END;

                IF @TrangThaiTT <> 0
                BEGIN
                    SELECT N'02';
                    RETURN;
                END;

                IF @ThanhCong = 1 AND @TrangThaiDon = 0 AND @TongDon = @TienTT
                BEGIN
                    SELECT @SoGhe = COUNT(*)
                    FROM dbo.ChiTietDatGhe
                    WHERE MaDonDatVe = @Don;

                    -- Giữ khóa trên các ghế của đơn trong lúc kiểm tra và xác nhận.
                    SELECT @SoGheConGiu = COUNT(*)
                    FROM dbo.SuatChieuGhe AS sg WITH (UPDLOCK, HOLDLOCK)
                    JOIN dbo.ChiTietDatGhe AS ct
                        ON ct.MaGhe = sg.MaGhe AND ct.MaDonDatVe = @Don
                    WHERE sg.MaSuatChieu = @Suat
                      AND sg.MaDonDatVe = @Don
                      AND sg.TrangThai = 1
                      AND sg.HetHanGiuLuc > SYSDATETIME();

                    IF @SoGhe > 0 AND @SoGhe = @SoGheConGiu
                    BEGIN
                        UPDATE dbo.SuatChieuGhe
                        SET TrangThai = 2, HetHanGiuLuc = NULL
                        WHERE MaSuatChieu = @Suat
                          AND MaDonDatVe = @Don
                          AND TrangThai = 1
                          AND MaGhe IN (
                              SELECT MaGhe FROM dbo.ChiTietDatGhe
                              WHERE MaDonDatVe = @Don
                          );

                        UPDATE dbo.DonDatVe
                        SET TrangThaiDon = 1, XacNhanLuc = SYSDATETIME()
                        WHERE MaDonDatVe = @Don;

                        UPDATE dbo.ChiTietDatGhe
                        SET MaTraCuu = CONVERT(nvarchar(36), NEWID()),
                            PhatHanhLuc = SYSDATETIME()
                        WHERE MaDonDatVe = @Don AND MaTraCuu IS NULL;

                        SET @CapVe = 1;
                    END;
                END;

                UPDATE dbo.ThanhToan
                SET TrangThaiThanhToan = CASE WHEN @ThanhCong = 1 THEN 1 ELSE 2 END,
                    MaGiaoDichCong = @MaGiaoDichCong,
                    XacNhanLuc = SYSDATETIME(),
                    DungXacNhanDon = @CapVe,
                    TrangThaiHoanTien =
                        CASE WHEN @ThanhCong = 1 AND @CapVe = 0 THEN 1 ELSE 0 END
                WHERE MaThanhToan = @ThanhToan;

                SELECT N'00';",
                        new SqlParameter("@ThamChieu", SqlDbType.NVarChar, 100)
                        {
                            Value = maThamChieu
                        },
                        new SqlParameter("@SoTienNhan", SqlDbType.BigInt)
                        {
                            Value = soTienNhan
                        },
                        new SqlParameter("@ThanhCong", SqlDbType.Bit)
                        {
                            Value = thanhCong
                        },
                        new SqlParameter("@MaGiaoDichCong", SqlDbType.NVarChar, 100)
                        {
                            Value = (object)maGiaoDichCong ?? DBNull.Value
                        }
                    ).Single();

                    giaoDich.Commit();

                    switch (ketQua)
                    {
                        case "00": return TraIpn("00", "Confirm Success");
                        case "01": return TraIpn("01", "Order not found");
                        case "02": return TraIpn("02", "Order already confirmed");
                        case "04": return TraIpn("04", "Invalid amount");
                        default: return TraIpn("99", "Unknown error");
                    }
                }
            }
            catch (System.Data.Common.DbException)
            {
                return TraIpn("99", "Database error");
            }
        }

        private JsonResult TraIpn(string ma, string thongBao)
        {
            return Json(new { RspCode = ma, Message = thongBao },
                JsonRequestBehavior.AllowGet);
        }

        private static bool ChuKyKhop(string chuKyTinh, string chuKyNhan)
        {
            if (chuKyNhan.Length != chuKyTinh.Length)
                return false;

            var saiKhac = 0;
            for (var i = 0; i < chuKyTinh.Length; i++)
                saiKhac |= chuKyTinh[i] ^ char.ToLowerInvariant(chuKyNhan[i]);

            return saiKhac == 0;
        }
        private ActionResult BaoLoi(int id, string noiDung)
        {
            TempData["LoiThanhToan"] = noiDung;
            return RedirectToAction("Index", new { id = id });
        }
    }

    public class MocThanhToan
    {
        public DateTime BayGio { get; set; }
        public DateTime? HetHan { get; set; }
        public int SoGheTrongDon { get; set; }
        public int SoGheConGiu { get; set; }
    }
    public class TomTatThanhToan
    {
        public int MaDonDatVe { get; set; }
        public byte TrangThaiDon { get; set; }
        public decimal TongTien { get; set; }
        public decimal TienVe { get; set; }
        public decimal TienCombo { get; set; }
        public int GiayConLai { get; set; }
    }
}
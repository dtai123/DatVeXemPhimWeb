using System.Data.SqlClient;
using System.Linq;
using System.Net.Mail;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Mvc;
using System.Web.Security;
using DatVeXemPhimWeb.Models;

namespace DatVeXemPhimWeb.Controllers
{
    public class TaiKhoanController : Controller
    {
        [HttpGet]
        public ActionResult Index(int? maSuatChieu)
        {
            Response.Cache.SetNoStore();
            ViewBag.MaSuatChieu = maSuatChieu > 0 ? maSuatChieu : null;

            if (Request.IsAuthenticated)
            {
                using (var db = new DatVeXemPhimEntities())
                {
                    ViewBag.VaiTroTaiKhoan = db.Database.SqlQuery<int>(@"
                        SELECT CAST(VaiTro AS int)
                        FROM dbo.TaiKhoan
                        WHERE TenDangNhap = @Ten AND TrangThai = 1;",
                        new SqlParameter("@Ten", User.Identity.Name)
                    ).SingleOrDefault();
                }
            }

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult DangKy(string tenDangNhap, string email,
            string matKhau, string nhapLaiMatKhau, int? maSuatChieu)
        {
            tenDangNhap = (tenDangNhap ?? "").Trim().ToLowerInvariant();
            email = (email ?? "").Trim();

            // Chỉ giữ dữ liệu có thể hiển thị lại trong biểu mẫu.
            TempData["TenDangKy"] = tenDangNhap.Length <= 50 ? tenDangNhap : "";
            TempData["EmailDangKy"] = email.Length <= 254 ? email : "";

            if (!Regex.IsMatch(tenDangNhap, @"\A[a-z0-9_.-]{4,50}\z"))
            {
                return QuayLai("Tên đăng nhập cần từ 4 đến 50 ký tự. Dùng chữ, số, dấu chấm, gạch dưới hoặc gạch ngang.", maSuatChieu, "LoiDangKy");
            }

            MailAddress diaChi;
            try
            {
                diaChi = new MailAddress(email);
            }
            catch (System.FormatException)
            {
                return QuayLai("Email chưa đúng định dạng.", maSuatChieu, "LoiDangKy");
            }
            catch (System.ArgumentException)
            {
                return QuayLai("Bạn hãy nhập email.", maSuatChieu, "LoiDangKy");
            }

            if (email.Length > 254 || diaChi.Address != email)
                return QuayLai("Email chưa đúng định dạng.", maSuatChieu, "LoiDangKy");

            if (string.IsNullOrWhiteSpace(matKhau) ||
                matKhau.Length < 12 ||
                Encoding.UTF8.GetByteCount(matKhau) > 72)
            {
                return QuayLai("Mật khẩu cần ít nhất 12 ký tự và tối đa 72 byte UTF-8.", maSuatChieu, "LoiDangKy");
            }

            if (matKhau != nhapLaiMatKhau)
                return QuayLai("Mật khẩu nhập lại chưa khớp.", maSuatChieu, "LoiDangKy");

            var matKhauBam = BCrypt.Net.BCrypt.HashPassword(matKhau, 12);

            try
            {
                using (var db = new DatVeXemPhimEntities())
                {
                    db.Database.ExecuteSqlCommand(@"
                        INSERT dbo.TaiKhoan
                            (TenDangNhap, Email, VaiTro, TrangThai, MatKhauBam)
                        VALUES (@Ten, @Email, 1, 1, @MatKhauBam);",
                        new SqlParameter("@Ten", tenDangNhap),
                        new SqlParameter("@Email", email),
                        new SqlParameter("@MatKhauBam", matKhauBam));
                }
            }
            catch (SqlException ex) when (ex.Number == 2601 || ex.Number == 2627)
            {
                return QuayLai("Tên đăng nhập đã được sử dụng.", maSuatChieu, "LoiDangKy");
            }

            TempData.Remove("TenDangKy");
            TempData.Remove("EmailDangKy");
            TempData["TenDangNhap"] = tenDangNhap;
            return QuayLai("Đã tạo tài khoản. Bạn có thể đăng nhập.",
                maSuatChieu, "ThongBaoTaiKhoan");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult DangNhap(string tenDangNhap, string matKhau, int? maSuatChieu)
        {
            tenDangNhap = (tenDangNhap ?? "").Trim().ToLowerInvariant();
            TempData["TenDangNhap"] = tenDangNhap.Length <= 50 ? tenDangNhap : "";

            if (tenDangNhap.Length == 0 || tenDangNhap.Length > 50 ||
                string.IsNullOrEmpty(matKhau) ||
                Encoding.UTF8.GetByteCount(matKhau) > 72)
            {
                return QuayLai("Tên đăng nhập hoặc mật khẩu không hợp lệ.", maSuatChieu, "LoiDangNhap");
            }

            using (var db = new DatVeXemPhimEntities())
            {
                var taiKhoan = db.Database.SqlQuery<TaiKhoanDangNhap>(@"
                    SELECT TenDangNhap, MatKhauBam, CAST(VaiTro AS int) AS VaiTro
                    FROM dbo.TaiKhoan
                    WHERE TenDangNhap = @Ten AND TrangThai = 1
                      AND MatKhauBam IS NOT NULL;",
                    new SqlParameter("@Ten", tenDangNhap)
                ).SingleOrDefault();

                if (taiKhoan == null ||
                    !BCrypt.Net.BCrypt.Verify(matKhau, taiKhoan.MatKhauBam))
                {
                    return QuayLai("Tên đăng nhập hoặc mật khẩu không hợp lệ.", maSuatChieu, "LoiDangNhap");
                }

                Session.Clear();
                TempData.Remove("TenDangNhap");
                FormsAuthentication.SetAuthCookie(taiKhoan.TenDangNhap, false);

                if (taiKhoan.VaiTro == 1 && maSuatChieu > 0)
                {
                    return RedirectToAction("Index", "SoDoGhe",
                        new { id = maSuatChieu.Value });
                }
            }

            return QuayLai("Đăng nhập thành công.", null, "ThongBaoTaiKhoan");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult DangXuat()
        {
            FormsAuthentication.SignOut();
            Session.Clear();
            Session.Abandon();
            return RedirectToAction("Index");
        }

        private ActionResult QuayLai(string thongBao, int? maSuatChieu, string khoaThongBao)
        {
            TempData[khoaThongBao] = thongBao;
            return RedirectToAction("Index",
                new { maSuatChieu = maSuatChieu > 0 ? maSuatChieu : null });
        }
    }

    public class TaiKhoanDangNhap
    {
        public string TenDangNhap { get; set; }
        public string MatKhauBam { get; set; }
        public int VaiTro { get; set; }
    }
}
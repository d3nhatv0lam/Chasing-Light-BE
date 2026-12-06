# Chasing Light — Backend API

[![CI](https://github.com/d3nhatv0lam/Chasing-Light-BE/actions/workflows/ci.yml/badge.svg)](https://github.com/d3nhatv0lam/Chasing-Light-BE/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-Supabase-3ECF8E?logo=supabase)
![Docker](https://img.shields.io/badge/Docker-Ready-2496ED?logo=docker)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

RESTful API server cho tựa game giải đố 2D **Chasing Light**, đảm nhiệm xác thực người chơi, quản lý hồ sơ cá nhân, lưu trữ & đồng bộ tiến độ 30 màn chơi và cung cấp bảng xếp hạng.

> **Frontend (Unity Client):** [d3nhatv0lam/Chasing-Light](https://github.com/d3nhatv0lam/Chasing-Light)

---

## Mục lục

- [Tính năng chính](#-tính-năng-chính)
- [Công nghệ sử dụng](#-công-nghệ-sử-dụng)
- [Danh sách API Endpoints](#-danh-sách-api-endpoints)
- [Yêu cầu hệ thống](#-yêu-cầu-hệ-thống)
- [Hướng dẫn cài đặt & Chạy dự án](#-hướng-dẫn-cài-đặt--chạy-dự-án)
- [Kiểm thử (Testing)](#-kiểm-thử-testing)
- [Cấu trúc thư mục](#-cấu-trúc-thư-mục)
- [Giấy phép (License)](#-giấy-phép-license)

---

## ✨ Tính năng chính

- **Xác thực & Quản lý tài khoản:** Đăng ký, đăng nhập Email/Password, đăng nhập OAuth, làm mới token (`Refresh Token`), khôi phục mật khẩu bằng mã OTP 8 số, đổi mật khẩu và thiết lập mật khẩu lần đầu cho tài khoản OAuth.
- **Hồ sơ người chơi & Avatar:** Xem và cập nhật tên hiển thị; tải lên hoặc gỡ ảnh đại diện qua Supabase Storage (hỗ trợ `.png`, `.jpg`, `.jpeg`, `.webp`, tối đa 2 MB).
- **Lưu & Đồng bộ thành tích màn chơi:** Ghi nhận kết quả hoàn thành từng màn chơi (số sao, thời gian, số bước đi), đồng bộ dữ liệu chơi offline từ client lên server và thống kê tổng hợp theo độ khó.
- **Bảng xếp hạng (Leaderboard):** Xếp hạng toàn cục theo tổng số sao đạt được và xếp hạng chi tiết cho từng màn chơi theo số sao, thời gian và số bước.
- **Chuẩn hóa phản hồi lỗi & Health Check:** Bắt lỗi tập trung qua middleware (`ErrorResponse`), kiểm tra trạng thái service tại `/health` phục vụ Docker và Cloud PaaS.

---

## 🛠 Công nghệ sử dụng

| Thành phần | Công nghệ / Thư viện |
|---|---|
| Framework | ASP.NET Core (`.NET 10`) |
| Database & ORM | PostgreSQL (Supabase) + Entity Framework Core (`Npgsql.EntityFrameworkCore.PostgreSQL`) |
| Authentication & Storage | Supabase Auth (JWT Bearer `RS256` / `ES256`) & Supabase Storage |
| Object Mapping | `Riok.Mapperly` |
| API Documentation | `Microsoft.AspNetCore.OpenApi` + `Scalar.AspNetCore` |
| Testing | `xUnit` (Unit Tests & Integration Tests) |
| Containerization | `Docker` & `Docker Compose` |

---

## 📡 Danh sách API Endpoints

<details>
<summary>Xem chi tiết các nhóm endpoint (`/api/v1/*` và hệ thống)</summary>

### Auth (`/api/v1/auth`)
| Method | Endpoint | Auth | Mô tả |
|---|---|---|---|
| `POST` | `/api/v1/auth/register` | Public | Đăng ký tài khoản mới |
| `POST` | `/api/v1/auth/login` | Public | Đăng nhập bằng email và mật khẩu |
| `POST` | `/api/v1/auth/oauth` | Public | Đăng nhập qua OAuth |
| `POST` | `/api/v1/auth/refresh` | Public | Làm mới Access Token bằng Refresh Token |
| `POST` | `/api/v1/auth/forgot-password` | Public | Gửi mã OTP 6 số về email để khôi phục mật khẩu |
| `POST` | `/api/v1/auth/verify-recovery-otp` | Public | Xác thực mã OTP và nhận Recovery Token |
| `POST` | `/api/v1/auth/reset-password` | Public | Đặt lại mật khẩu mới bằng Recovery Token |
| `POST` | `/api/v1/auth/change-password` | Bearer JWT | Đổi mật khẩu chủ động |
| `POST` | `/api/v1/auth/set-password` | Bearer JWT | Thiết lập mật khẩu lần đầu cho tài khoản OAuth |

### Profiles (`/api/v1/profiles`)
| Method | Endpoint | Auth | Mô tả |
|---|---|---|---|
| `GET` | `/api/v1/profiles/me` | Bearer JWT | Lấy thông tin hồ sơ của người dùng hiện tại |
| `GET` | `/api/v1/profiles/{id}` | Bearer JWT | Lấy thông tin hồ sơ theo `Guid` |
| `PATCH` | `/api/v1/profiles/me` | Bearer JWT | Cập nhật tên hiển thị |
| `POST` | `/api/v1/profiles/me/avatar` | Bearer JWT | Tải lên ảnh đại diện (`multipart/form-data`, ≤ 2 MB) |
| `DELETE` | `/api/v1/profiles/me/avatar` | Bearer JWT | Gỡ ảnh đại diện về mặc định |

### Records (`/api/v1/records`)
| Method | Endpoint | Auth | Mô tả |
|---|---|---|---|
| `GET` | `/api/v1/records/me` | Bearer JWT | Lấy tổng hợp thành tích các màn chơi của người dùng |
| `POST` | `/api/v1/records/complete` | Bearer JWT | Ghi nhận hoàn thành một màn chơi |
| `POST` | `/api/v1/records/sync` | Bearer JWT | Đồng bộ hàng loạt thành tích từ client lên server |

### Leaderboards (`/api/v1/leaderboards`)
| Method | Endpoint | Auth | Mô tả |
|---|---|---|---|
| `GET` | `/api/v1/leaderboards/global?limit=50` | Public | Bảng xếp hạng toàn cục theo tổng số sao (tối đa 100) |
| `GET` | `/api/v1/leaderboards/stage/{stageId}?limit=50` | Public | Bảng xếp hạng của một màn chơi cụ thể (tối đa 100) |

### Hệ thống & Tài liệu API
| Method | Endpoint | Auth | Mô tả |
|---|---|---|---|
| `GET` | `/health` | Public | Health check cho Docker / Cloud PaaS |
| `GET` | `/scalar/v1` | Public | Giao diện tài liệu API Scalar (chỉ bật ở `Development`) |

</details>

---

## 📋 Yêu cầu hệ thống

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (nếu chạy trực tiếp bằng CLI)
- [Docker](https://www.docker.com/) & Docker Compose (nếu chạy bằng container)
- Một project [Supabase](https://supabase.com/) đã cấu hình PostgreSQL, Authentication và Storage bucket

---

## 🚀 Hướng dẫn cài đặt & Chạy dự án

### Bước 1: Clone repository

```bash
git clone https://github.com/d3nhatv0lam/Chasing-Light-BE.git
cd Chasing-Light-BE
```

### Bước 2: Thiết lập Database & Storage trên Supabase

Thực hiện lần lượt 3 bước sau trên project Supabase của bạn:

1. **Tạo Schema, Index & Trigger:**
   Mở **Supabase SQL Editor** và chạy toàn bộ nội dung file [`src/ChasingLight.Api/create-supabase-db.sql`](src/ChasingLight.Api/create-supabase-db.sql) để tạo 3 bảng (`public.profiles`, `public.stages`, `public.user_records`), các index xếp hạng và trigger `on_auth_user_created` (tự động tạo hồ sơ người chơi khi đăng ký bằng Email hoặc OAuth).

2. **Tạo Storage Bucket cho Avatar:**
   Trong **Supabase Dashboard → Storage**, tạo một bucket ở chế độ **Public** tên là **`avatars`** (phục vụ API tải lên và gỡ ảnh đại diện).

3. **Khởi tạo dữ liệu màn chơi (Seed Stages):**
   Chạy nội dung file [`seed_stages.sql`](seed_stages.sql) trong **Supabase SQL Editor** (hoặc `psql`) để nạp 30 màn chơi cho 3 độ khó (`0 = Easy`, `1 = Normal/Medium`, `2 = Hard`, mỗi độ khó 10 màn).

   > [!NOTE]
   > File `seed_stages.sql` được xuất trực tiếp từ các `StageAsset` bên repo [Chasing-Light](https://github.com/d3nhatv0lam/Chasing-Light) qua menu **`Chasing Light > Export Seed Stages SQL`** trong Unity Editor để khớp 1-1 `id` (UUID), `stage_number` và `difficulty`. Khi thêm hoặc sửa màn chơi ở FE, chỉ cần export lại file này và chạy lại SQL trên Supabase (`ON CONFLICT (id) DO UPDATE`).

### Bước 3: Chuẩn bị cấu hình môi trường

Tạo file cấu hình từ mẫu [`src/ChasingLight.Api/appsettings.example.json`](src/ChasingLight.Api/appsettings.example.json) với 3 thông số bắt buộc:

```json
{
  "ConnectionStrings": {
    "SupabaseDatabase": "Host=YOUR_SUPABASE_POOLER_HOST;Port=6543;Database=postgres;Username=YOUR_SUPABASE_USERNAME;Password=YOUR_PASSWORD;Pooling=true;"
  },
  "Supabase": {
    "Url": "https://YOUR_PROJECT_REF.supabase.co",
    "PublishableKey": "YOUR_SUPABASE_PUBLISHABLE_KEY"
  }
}
```

### Bước 4: Chạy server

#### Cách 1: Chạy local với .NET CLI

1. Copy mẫu sang `src/ChasingLight.Api/appsettings.Development.json` (hoặc lưu bằng `dotnet user-secrets` trong `src/ChasingLight.Api`).
2. Chạy ứng dụng:

```bash
dotnet restore
dotnet run --project src/ChasingLight.Api
```

Mặc định server lắng nghe ở `http://localhost:5013` (hoặc `https://localhost:7296;http://localhost:5013` với profile `https` trong `launchSettings.json`).

#### Cách 2: Chạy với Docker Compose

1. Tạo file `src/ChasingLight.Api/appsettings.Production.json` chứa cấu hình kết nối Supabase của bạn (file này được mount read-only vào `/app/appsettings.Production.json` trong container).
2. Build và khởi động container:

```bash
docker compose up -d --build
```

Container chạy ở môi trường `Production` và ánh xạ cổng **`5013:8080`**, truy cập API tại `http://localhost:5013`.

#### Cách 3: Chạy trực tiếp từ Docker Hub với Docker Compose (không cần build source)

Image được GitHub Actions tự động build và đẩy lên Docker Hub (`d3nhatv0lam/chasing-light-api`) sau khi vượt qua toàn bộ bộ test khi merge vào `main` hoặc tạo release tag `v*` (kèm các tag `latest`, `sha-<commit>` và semver).

File cấu hình secret `appsettings.Production.json` **không** được nhúng vào image mà được mount read-only từ máy host lúc chạy:

1. Đảm bảo đã có file `src/ChasingLight.Api/appsettings.Production.json` (tạo từ mẫu `appsettings.example.json`).
2. Kéo image mới nhất và khởi chạy bằng `docker-compose.prod.yml`:

```bash
docker compose -f docker-compose.prod.yml pull
docker compose -f docker-compose.prod.yml up -d
```

> [!TIP]
> Có thể chỉ định phiên bản cụ thể (hoặc rollback) bằng `IMAGE_TAG` và đổi đường dẫn file cấu hình (khi deploy lên VPS không clone source) bằng `APPSETTINGS_PATH`:
> ```bash
> IMAGE_TAG=sha-e2d9adb APPSETTINGS_PATH=./appsettings.Production.json docker compose -f docker-compose.prod.yml up -d
> ```

### Kiểm tra sau khi chạy

- Kiểm tra trạng thái:
  ```bash
  curl http://localhost:5013/health
  ```
- Mở tài liệu tương tác **Scalar UI** (khi chạy `Development`):
  `http://localhost:5013/scalar/v1`

---

## 🧪 Kiểm thử (Testing)

Dự án bao gồm cả **Unit Tests** và **Integration Tests** trong `tests/ChasingLight.Api.Tests`:

```bash
dotnet test tests/ChasingLight.Api.Tests/ChasingLight.Api.Tests.csproj --configuration Release
```

---

## 📁 Cấu trúc thư mục

```text
Chasing-Light-BE/
├── src/
│   └── ChasingLight.Api/
│       ├── Controllers/        # Auth, Profiles, Records, Leaderboard endpoints
│       ├── DTOs/               # Request/Response DTOs theo từng module
│       ├── Entities/           # Profile, Stage, UserRecord, Difficulty
│       ├── Exceptions/         # AppException, NotFoundException
│       ├── Infrastructures/    # DbContext, Supabase Auth/Storage, Extensions, Middlewares
│       ├── Mappers/            # Mapperly mappers
│       ├── Services/           # Business logic & Interfaces
│       ├── Program.cs          # Cấu hình pipeline, OpenAPI/Scalar, /health
│       ├── appsettings.example.json
│       └── create-supabase-db.sql  # Script tạo bảng, index & trigger trên Supabase
├── tests/
│   └── ChasingLight.Api.Tests/ # Unit tests, Integration tests & Test helpers
├── .github/workflows/ci.yml    # GitHub Actions CI/CD: build, test & đẩy Docker image lên Docker Hub
├── Directory.Build.props
├── Dockerfile
├── docker-compose.yml
├── docker-compose.prod.yml     # Kéo image trực tiếp từ Docker Hub & mount appsettings.Production.json
└── LICENSE
```

---

## 📄 Giấy phép (License)

Dự án được phát hành theo giấy phép **MIT License** — xem chi tiết tại [`LICENSE`](LICENSE).

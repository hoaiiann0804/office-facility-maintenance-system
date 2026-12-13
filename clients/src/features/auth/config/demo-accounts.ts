import type { AuthUser, RoleName } from "../../../entities/auth/model/types";

export interface QuickLogin {
  label: string;
  email: string;
  password: string;
  role: AuthUser["roleName"];
  hint: string;
}

export const DEV_QUICK_LOGINS: QuickLogin[] = [
  {
    label: "Admin",
    email: "admin@test.com",
    password: import.meta.env.VITE_DEV_QUICK_LOGIN_PASSWORD ?? "",
    role: "Admin",
    hint: "Full access and configuration",
  },
  {
    label: "Manager",
    email: "manager@test.com",
    password: import.meta.env.VITE_DEV_QUICK_LOGIN_PASSWORD ?? "",
    role: "Manager",
    hint: "Department scope and assignment",
  },
  {
    label: "Technician",
    email: "technician@test.com",
    password: import.meta.env.VITE_DEV_QUICK_LOGIN_PASSWORD ?? "",
    role: "Technician",
    hint: "Execution and status updates",
  },
  {
    label: "Staff",
    email: "staff@test.com",
    password: import.meta.env.VITE_DEV_QUICK_LOGIN_PASSWORD ?? "",
    role: "Staff",
    hint: "Create tickets and track progress",
  },
];

// Public demo entry selects a bounded business persona; credentials are never shipped to browsers.
export const DEMO_PERSONAS: Array<{
  label: string;
  role: RoleName;
  hint: string;
}> = [
  {
    label: "Demo Admin",
    role: "Admin",
    hint: "Quản trị dữ liệu và cấu hình trong môi trường demo",
  },
  {
    label: "Demo Manager",
    role: "Manager",
    hint: "Điều phối & giám sát SLA",
  },
  {
    label: "Demo Kỹ thuật",
    role: "Technician",
    hint: "Xử lý sự cố & nghiệm thu",
  },
  {
    label: "Demo Nhân viên",
    role: "Staff",
    hint: "Tạo yêu cầu & theo dõi phiếu",
  },
];

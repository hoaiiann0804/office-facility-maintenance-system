export type RoleName = "Admin" | "Manager" | "Technician" | "Staff";

export interface AuthUser {
  id: number;
  fullName: string;
  email: string;
  roleName: RoleName;
  departmentId: number;
  departmentName?: string | null;
  departmentIsMaintenanceTeam: boolean;
  isActive: boolean;
  mustChangePassword: boolean;
}

export interface LoginRequest {
  email: string;
  password: string;
}

export interface LoginResponse {
  user: AuthUser;
  mustChangePassword: boolean;
  isDemoSession: boolean;
  csrfToken: string | null;
}

export interface ChangePasswordResponse extends LoginResponse {
  message: string;
}

export interface ChangePasswordRequest {
  currentPassword: string;
  newPassword: string;
}

export interface AuthSession {
  user: AuthUser;
  /** Cờ giao diện; server vẫn tự kiểm tra quyền và demo claim. */
  isDemoSession?: boolean;
}

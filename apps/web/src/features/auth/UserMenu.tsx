import { useNavigate } from "react-router-dom";
import { LogOut, UserRound } from "lucide-react";

import { useCurrentUser, useLogout } from "./useAuth";

export function UserMenu() {
  const navigate = useNavigate();

  const { data: user, isLoading } = useCurrentUser();
  const logout = useLogout();

  const handleLogout = async () => {
    try {
      await logout.mutateAsync();
      navigate("/login", { replace: true });
    } catch {
      // Keep the current session UI if logout fails.
    }
  };

  if (isLoading || !user) {
    return null;
  }

  return (
    <div className="flex items-center gap-3">
      <div className="flex min-w-0 items-center gap-2">
        <UserRound size={20} className="shrink-0 text-muted" />

        <div className="min-w-0">
          <p className="truncate text-sm font-medium text-ink">
            {user.displayName}
          </p>

          <p className="truncate text-xs text-muted">{user.email}</p>
        </div>
      </div>

      <button
        type="button"
        onClick={handleLogout}
        disabled={logout.isPending}
        className="flex items-center gap-2 rounded-md border border-border px-3 py-2 text-sm text-ink transition-colors hover:bg-canvas disabled:opacity-60"
      >
        <LogOut size={16} />
        {logout.isPending ? "Signing out..." : "Logout"}
      </button>
    </div>
  );
}

export default UserMenu;

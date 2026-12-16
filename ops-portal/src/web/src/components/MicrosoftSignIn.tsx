import { Button } from "@/components/ui/button";

const signInAddress = "/.auth/login/aad?post_login_redirect_uri=/";

/** "Sign in with Microsoft" in Microsoft's light style, logo unchanged (Microsoft's branding guidelines). */
export function MicrosoftSignIn() {
  return (
    <Button
      asChild
      className="h-[41px] gap-3 self-start rounded-none border border-[#8C8C8C] bg-white px-3 font-['Segoe_UI',sans-serif] text-[15px] font-semibold text-[#5E5E5E] hover:bg-slate-100"
    >
      <a href={signInAddress}>
        <svg width="21" height="21" viewBox="0 0 21 21" aria-hidden="true">
          <rect x="0" y="0" width="10" height="10" fill="#F25022" />
          <rect x="11" y="0" width="10" height="10" fill="#7FBA00" />
          <rect x="0" y="11" width="10" height="10" fill="#00A4EF" />
          <rect x="11" y="11" width="10" height="10" fill="#FFB900" />
        </svg>
        Sign in with Microsoft
      </a>
    </Button>
  );
}

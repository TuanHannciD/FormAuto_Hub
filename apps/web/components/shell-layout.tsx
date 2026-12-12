"use client";

import Link from "next/link";
import { useEffect, useId, type ReactNode } from "react";
import { Menu, X } from "lucide-react";
import { Button, Dialog, DialogContent, DialogTitle, DialogClose } from "./ui";

export const shellNavItemStyles = "group flex min-h-11 items-center gap-3 rounded-xl px-3 py-2 text-xs font-semibold text-inverse-muted transition hover:bg-inverse-foreground/10 hover:text-inverse-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-accent";
export const shellNavActiveStyles = "bg-primary/35 text-inverse-foreground";

function ShellBrand({ subtitle }: { subtitle: string }) {
  return <Link href="/" className="group flex min-w-0 min-h-11 items-center gap-2.5 rounded-xl text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-accent lg:gap-3">
    <span aria-hidden="true" className="grid h-10 w-10 shrink-0 grid-cols-3 items-end gap-0.5 rounded-xl bg-primary p-2.5 transition-colors group-hover:bg-primary-hover">
      <span className="h-[42%] rounded-sm bg-inverse-foreground/75" /><span className="h-[68%] rounded-sm bg-inverse-foreground/90" /><span className="h-full rounded-sm bg-inverse-foreground" />
    </span>
    <span className="min-w-0"><strong className="block whitespace-nowrap text-base font-extrabold tracking-tight lg:text-[17px]">FormAuto <span className="text-primary">Hub</span></strong><span className="mt-0.5 block text-[11px] font-medium text-secondary-foreground">{subtitle}</span></span>
  </Link>;
}

export function ShellLayout({ children, navigation, subtitle, heading, actions, mobileOpen, onMobileChange, wide = false }: {
  children: ReactNode; navigation: ReactNode; subtitle: string; heading: ReactNode; actions: ReactNode;
  mobileOpen: boolean; onMobileChange: (open: boolean) => void;
  wide?: boolean;
}) {
  const menuId = useId();
  useEffect(() => {
    const breakpoint = window.matchMedia("(min-width: 1024px)");
    const closeAtDesktop = () => { if (breakpoint.matches) onMobileChange(false); };
    closeAtDesktop();
    breakpoint.addEventListener("change", closeAtDesktop);
    return () => breakpoint.removeEventListener("change", closeAtDesktop);
  }, [onMobileChange]);
  return <div className="min-h-dvh bg-surface-subtle">
    <div className="fixed inset-y-4 left-4 z-20 hidden w-[244px] flex-col gap-3 lg:flex">
      <div className="flex h-[60px] shrink-0 items-center rounded-2xl border border-primary-border bg-primary-soft/60 px-4"><ShellBrand subtitle={subtitle} /></div>
      <aside className="min-h-0 flex-1 overflow-y-auto rounded-2xl bg-surface-inverse px-4 py-4 text-inverse-foreground">
        {navigation}
      </aside>
    </div>
    <Dialog open={mobileOpen} onOpenChange={onMobileChange} className="ml-3 mr-auto max-w-[290px]">
      <DialogContent id={menuId} className="max-h-[calc(100dvh-2rem)] overflow-hidden" contentClassName="flex max-h-[calc(100dvh-2rem)] flex-col">
        <div className="flex shrink-0 items-center justify-between gap-2 border-b border-border bg-primary-soft px-4 py-3"><ShellBrand subtitle={subtitle} /><DialogClose size="icon" aria-label="Đóng menu"><X aria-hidden="true" size={18} /></DialogClose></div>
        <DialogTitle className="sr-only">Điều hướng</DialogTitle>
        <aside aria-label="Menu di động" className="min-h-0 overflow-y-auto bg-surface-inverse px-[18px] py-4 text-inverse-foreground">
          {navigation}
        </aside>
      </DialogContent>
    </Dialog>
    <main className="min-w-0 pt-4 lg:pl-[260px]">
      <div className={`w-full px-4 sm:px-6 xl:px-12 ${wide ? "max-w-[1616px]" : "max-w-[1376px]"}`}>
        <header className="sticky top-4 z-10 flex min-h-[60px] items-center justify-between gap-2 rounded-2xl border border-border bg-surface/95 px-3 backdrop-blur sm:gap-3 sm:px-5">
          <div className="flex min-w-0 items-center gap-3">
            <Button type="button" variant="secondary" aria-label="Mở menu" aria-expanded={mobileOpen} aria-controls={menuId} className="h-11 w-11 shrink-0 rounded-xl px-0 lg:hidden" onClick={() => onMobileChange(true)}><Menu aria-hidden="true" size={20} /></Button>
            {heading}
          </div>
          <div className="flex shrink-0 items-center gap-2">{actions}</div>
        </header>
        <div className="py-5 sm:py-6">{children}</div>
      </div>
    </main>
  </div>;
}

import type { ReactNode } from "react";
import { EmptyState, KeyValueRow, MobileRecord, MobileRecordList } from "@/components/ui";
import { cn } from "@/lib/utils";

const tableLayouts = {
  500: { rows: "[@container_(min-width:500px)]:block", cards: "[@container_(min-width:500px)]:hidden" },
  720: { rows: "[@container_(min-width:720px)]:block", cards: "[@container_(min-width:720px)]:hidden" },
  760: { rows: "[@container_(min-width:760px)]:block", cards: "[@container_(min-width:760px)]:hidden" },
  860: { rows: "[@container_(min-width:860px)]:block", cards: "[@container_(min-width:860px)]:hidden" },
  980: { rows: "[@container_(min-width:980px)]:block", cards: "[@container_(min-width:980px)]:hidden" },
  1000: { rows: "[@container_(min-width:1000px)]:block", cards: "[@container_(min-width:1000px)]:hidden" }
};

export type BaseTableColumn<T> = {
  key: string;
  header: ReactNode;
  mobileLabel?: string;
  render: (item: T) => ReactNode;
  className?: string;
  headerClassName?: string;
  hideOnMobile?: boolean;
};

export function BaseTable<T>({
  items,
  columns,
  getRowKey,
  emptyTitle,
  emptyDetail,
  minTableWidth = 720,
  mobileFooter
}: {
  items: T[];
  columns: Array<BaseTableColumn<T>>;
  getRowKey: (item: T) => string;
  emptyTitle: string;
  emptyDetail: string;
  minTableWidth?: keyof typeof tableLayouts;
  mobileFooter?: (item: T) => ReactNode;
}) {
  if (items.length === 0) {
    return <EmptyState title={emptyTitle} detail={emptyDetail} />;
  }

  const layout = tableLayouts[minTableWidth];
  return (
    <div className="min-w-0 [container-type:inline-size]">
      <MobileRecordList className={layout.cards}>
        {items.map((item) => (
          <MobileRecord key={getRowKey(item)}>
            {columns
              .filter((column) => !column.hideOnMobile)
              .map((column) => (
                <KeyValueRow
                  key={column.key}
                  label={String(column.mobileLabel ?? column.header)}
                  value={column.render(item)}
                />
              ))}
            {mobileFooter?.(item)}
          </MobileRecord>
        ))}
      </MobileRecordList>
      <div role="region" aria-label="Bảng dữ liệu" tabIndex={0} className={cn("hidden min-w-0 overflow-x-auto rounded-lg focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary", layout.rows)}>
        <table className="w-full text-left text-sm" style={{ minWidth: minTableWidth }}>
          <thead className="bg-surface-subtle text-xs text-secondary-foreground">
            <tr>
              {columns.map((column) => (
                <th key={column.key} className={cn("px-3 py-2 font-semibold", column.headerClassName)}>
                  {column.header}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {items.map((item) => (
              <tr className="border-t border-border" key={getRowKey(item)}>
                {columns.map((column) => (
                  <td key={column.key} className={cn("px-3 py-2.5 align-top", column.className)}>
                    {column.render(item)}
                  </td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  );
}

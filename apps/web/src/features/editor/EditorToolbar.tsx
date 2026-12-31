import * as Tooltip from '@radix-ui/react-tooltip';
import { useEditorState, type Editor } from '@tiptap/react';
import {
  AlignCenter,
  AlignJustify,
  AlignLeft,
  AlignRight,
  Bold,
  ChevronDown,
  Italic,
  List,
  ListOrdered,
  Quote,
  Redo2,
  Strikethrough,
  Underline,
  Undo2,
  RemoveFormatting,
  type LucideIcon,
} from 'lucide-react';
import { Button } from '@/components/ui/button';

export function Tool({
  icon: Icon,
  label,
  active,
  disabled,
  onClick,
}: {
  icon: LucideIcon;
  label: string;
  active?: boolean;
  disabled?: boolean;
  onClick: () => void;
}) {
  return (
    <Tooltip.Root>
      <Tooltip.Trigger asChild>
        <Button
          type="button"
          size="icon"
          variant="ghost"
          className="size-8 shrink-0 text-slate-700 hover:bg-slate-100 aria-pressed:bg-indigo-100 aria-pressed:text-primary"
          aria-label={label}
          aria-pressed={active}
          disabled={disabled}
          onMouseDown={(e) => e.preventDefault()}
          onClick={onClick}
        >
          <Icon size={17} aria-hidden />
        </Button>
      </Tooltip.Trigger>
      <Tooltip.Portal>
        <Tooltip.Content sideOffset={5} className="z-30 rounded bg-ink px-2 py-1 text-xs text-white">
          {label}
        </Tooltip.Content>
      </Tooltip.Portal>
    </Tooltip.Root>
  );
}

function Choice({
  label,
  items,
  value,
  onChange,
  width,
}: {
  label: string;
  items: string[];
  value: string;
  onChange: (value: string) => void;
  width: string;
}) {
  return (
    <div className={'relative shrink-0 ' + width}>
      <select
        aria-label={label}
        value={value}
        onChange={(e) => onChange(e.target.value)}
        className="h-8 w-full cursor-pointer appearance-none truncate rounded-md pl-2 pr-5 text-[13px] font-medium hover:bg-slate-100 focus-visible:outline-primary"
      >
        {items.map((item) => (
          <option key={item}>{item}</option>
        ))}
      </select>
      <ChevronDown aria-hidden size={13} className="pointer-events-none absolute top-2.5 right-1" />
    </div>
  );
}

function Divider() {
  return <span className="mx-1.5 h-5 w-px shrink-0 bg-border" />;
}

const blocks = ['Normal text', 'Heading 1', 'Heading 2', 'Heading 3'];
const fonts = ['Inter', 'Merriweather', 'Georgia', 'JetBrains Mono', 'Arial'];
const sizes = ['12', '14', '16', '18', '24', '32'];
const alignment = { left: AlignLeft, center: AlignCenter, right: AlignRight, justify: AlignJustify };

export function EditorToolbar({ editor }: { editor: Editor }) {
  const selection = useEditorState({
    editor,
    selector: ({ editor: e }) => ({
      undo: e.can().undo(),
      redo: e.can().redo(),
      level: e.getAttributes('heading').level ?? 0,
      font: e.getAttributes('textStyle').fontFamily ?? 'Inter',
      size: e.getAttributes('textStyle').fontSize?.replace('px', '') ?? '16',
      bold: e.isActive('bold'),
      italic: e.isActive('italic'),
      underline: e.isActive('underline'),
      strike: e.isActive('strike'),
      bullet: e.isActive('bulletList'),
      ordered: e.isActive('orderedList'),
      quote: e.isActive('blockquote'),
      align: Object.keys(alignment).find((textAlign) => e.isActive({ textAlign })) ?? 'left',
    }),
  });
  const chain = () => editor.chain().focus();
  return (
    <div role="group" aria-label="Formatting" className="overflow-x-auto border-t border-border">
      <div className="mx-auto flex w-max items-center gap-0.5 px-3 py-2">
        <Tool label="Undo" icon={Undo2} disabled={!selection.undo} onClick={() => chain().undo().run()} />
        <Tool label="Redo" icon={Redo2} disabled={!selection.redo} onClick={() => chain().redo().run()} />
        <Divider />
        <Choice
          label="Paragraph style"
          items={blocks}
          value={blocks[selection.level]}
          width="w-28"
          onChange={(value) => {
            const level = blocks.indexOf(value);
            if (level === 0) chain().setParagraph().run();
            else
              chain()
                .setHeading({ level: level as 1 | 2 | 3 })
                .run();
          }}
        />
        <Divider />
        <Choice
          label="Font"
          items={fonts}
          value={selection.font}
          width="w-32"
          onChange={(font) => chain().setFontFamily(font).run()}
        />
        <Choice
          label="Font size"
          items={sizes}
          value={selection.size}
          width="w-14"
          onChange={(size) =>
            chain()
              .setFontSize(size + 'px')
              .run()
          }
        />
        <Divider />
        <Tool label="Bold" icon={Bold} active={selection.bold} onClick={() => chain().toggleBold().run()} />
        <Tool
          label="Italic"
          icon={Italic}
          active={selection.italic}
          onClick={() => chain().toggleItalic().run()}
        />
        <Tool
          label="Underline"
          icon={Underline}
          active={selection.underline}
          onClick={() => chain().toggleUnderline().run()}
        />
        <Tool
          label="Strikethrough"
          icon={Strikethrough}
          active={selection.strike}
          onClick={() => chain().toggleStrike().run()}
        />
        <Divider />
        {Object.entries(alignment).map(([align, icon]) => (
          <Tool
            key={align}
            label={align === 'justify' ? 'Justify' : 'Align ' + align}
            icon={icon}
            active={selection.align === align}
            onClick={() => chain().setTextAlign(align).run()}
          />
        ))}
        <Divider />
        <Tool
          label="Bullet list"
          icon={List}
          active={selection.bullet}
          onClick={() => chain().toggleBulletList().run()}
        />
        <Tool
          label="Numbered list"
          icon={ListOrdered}
          active={selection.ordered}
          onClick={() => chain().toggleOrderedList().run()}
        />
        <Tool
          label="Block quote"
          icon={Quote}
          active={selection.quote}
          onClick={() => chain().toggleBlockquote().run()}
        />
        <Divider />
        <Tool
          label="Clear formatting"
          icon={RemoveFormatting}
          onClick={() => chain().unsetAllMarks().clearNodes().run()}
        />
      </div>
    </div>
  );
}

const fs=require('fs'), path=require('path');
const root=process.argv[2] || 'lucide';
const icons=require(root), svg={};
for(const name of 'Plus Image ClipboardPaste Images FileText FilePlus2 FolderOpen Camera ArrowDownToLine FileDown Shrink FileStack Scissors Crop Trash2 Copy RotateCw RotateCcw Undo2 Redo2 LayoutGrid Check CheckCheck CircleCheck ChevronDown ChevronRight ChevronLeft ChevronsLeft ChevronsRight ChevronUp ArrowUp ArrowDown Sun Moon Monitor Settings2 CircleHelp ShieldCheck Shield Lock KeyRound WifiOff Ellipsis X Menu SquareDashed MousePointer2 PanelLeft PanelRight ZoomIn ZoomOut Maximize Maximize2 Minimize2 Scan ScanLine Download Info RefreshCw FlipHorizontal Move GripVertical Scaling SlidersHorizontal ListChecks Layers Files SquareCheck Square LoaderCircle Save Crosshair Smartphone FileOutput ListOrdered Upload CloudOff Pencil CheckCircle2 CircleAlert Minus RotateCcwSquare Clipboard ClipboardCheck'.split(' ')){
  if(!icons[name]){console.warn(name);continue}
  svg[name]='<svg aria-hidden="true" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">'+icons[name].map(([n,a])=>'<'+n+' '+Object.entries(a).filter(([k])=>k!=='key').map(([k,v])=>k+'="'+v+'"').join(' ')+'/>').join('')+'</svg>';
}
fs.writeFileSync('icons.js','export const icons = '+JSON.stringify(svg)+';\n');
fs.copyFileSync(path.join(root==='lucide'?path.dirname(require.resolve('lucide/package.json')):root,'LICENSE'),'LUCIDE-LICENSE.txt');

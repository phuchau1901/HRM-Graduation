import QRCode from 'qrcode';
export function draw(canvas,payload){return QRCode.toCanvas(canvas,JSON.stringify(payload),{width:256,margin:4,errorCorrectionLevel:'M',color:{dark:'#17243b',light:'#ffffff'}});}

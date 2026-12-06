const el = id => document.getElementById(id);
const video = document.querySelector('video');
const statusText = text => el('status').textContent = text;

let directory, stream, clicks;
el('folder').onclick = async () => {
  try {
    directory = await window.showDirectoryPicker({mode:'readwrite'});
    el('start').disabled = false;
    statusText('Folder: ' + directory.name);
  } catch (error) { statusText(error.message); }
};
async function capture() {
  try {
    if (!video.videoWidth) throw Error('Waiting for the first video frame');
    const canvas = document.createElement('canvas');
    canvas.width = video.videoWidth;
    canvas.height = video.videoHeight;
    canvas.getContext('2d').drawImage(video, 0, 0);
    const png = await new Promise(resolve => canvas.toBlob(resolve, 'image/png'));
    if (!png) throw Error('PNG encoding failed');
    const name = 'Reefkeeper-' + new Date().toISOString().replace(/[:.]/g,'-') + '-' + crypto.randomUUID().slice(0,8) + '.png';
    const file = await directory.getFileHandle(name, {create:true});
    const writer = await file.createWritable();
    await writer.write(png);
    await writer.close();
    el('saved').textContent = 'Saved: ' + name;
  } catch (error) { el('saved').textContent = 'Capture failed: ' + error.message; }
}
el('test').onclick = capture;
function end(message) {
  el('test').disabled = true;
  clicks?.close();
  clicks = null;
  stream?.getTracks().forEach(track => track.stop());
  stream = video.srcObject = null;
  el('folder').disabled = el('start').disabled = false;
  el('stop').disabled = true;
  statusText(message);
}
el('stop').onclick = () => end('Stopped');
el('start').onclick = async () => {
  el('folder').disabled = el('start').disabled = true;
  try {
    stream = await navigator.mediaDevices.getDisplayMedia({video:true,audio:false});
    stream.getVideoTracks()[0].onended = () => end('Stopped');
    video.srcObject = stream;
    await video.play();
    el('test').disabled = false;
    let presses = 0;
    el('input').textContent = 'Middle clicks received: 0';
    clicks = new EventSource('/clicks');
    clicks.addEventListener('ready', () => statusText('Ready. Press the mouse wheel to save a screenshot.'));
    clicks.addEventListener('capture', () => {
      el('input').textContent = 'Middle clicks received: ' + (++presses);
      capture();
    });
    clicks.onerror = () => statusText('Mouse connection interrupted. Reconnecting...');
    el('stop').disabled = false;
  } catch (error) { end(error.message); }
};


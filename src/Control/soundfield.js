// VoxH · A folded ribbon of type. No audio input or network access.
const VoxField = {
  mount(parent) {
    const canvas = document.createElement("canvas");
    canvas.className = "soundfield";
    canvas.setAttribute("aria-hidden","true");
    parent.prepend(canvas);
    const ctx = canvas.getContext("2d");
    const reduce = matchMedia("(prefers-reduced-motion: reduce)");
    let frame=0, last=0, elapsed=0, paused=false, width=0, height=0;
    const {sin,cos,PI} = Math;

    // Cache each ink mark once at device resolution to keep the animation light.
    const marks = [".", "·", ":", "ı", "/", "+", "v", "h"].map(glyph=>{
      const tile=document.createElement("canvas");
      tile.width=tile.height=24;
      const pen=tile.getContext("2d");
      pen.fillStyle="#363932"; pen.font='16px Consolas,monospace';
      pen.textAlign="center"; pen.textBaseline="middle"; pen.fillText(glyph,12,12);
      return tile;
    });

    function draw(){
      ctx.clearRect(0,0,width,height);
      const t=elapsed*.00032, count=Math.ceil(width/5);
      for(let i=-1;i<=count+1;i++){
        const u=i/count, x=u*width;
        const edge=Math.min(1,Math.max(0,(Math.abs(u-.5)-.11)*3.3));
        if(edge===0)continue;
        const phase=2*PI*u;
        const base=.5+.14*sin(phase*1.48-t*.58+.66)+.053*cos(phase*2.9+t*.8);
        const amp=.16+.044*cos(phase*3-t*.7)+.018*sin(t);
        for(let j=0;j<41;j++){
          const v=j/40, z=2*v-1;
          const fold=phase*1.96+t+z*1.4;
          const y=height*(base+amp*(z*.82+sin(fold)*.98)+.04*cos(phase*4+z*2-t*.44));
          const shade=(1+cos(fold+.35))*.5;
          const ink=(i*13+j*19+Math.floor(i/7)*11)&31;
          const glyph=ink<16?ink%2:ink<26?2+ink%3:ink<30?5:6+ink%2;
          ctx.globalAlpha=edge*edge*(.24+.49*shade)*(.68+.32*sin(v*PI));
          ctx.drawImage(marks[glyph],x-6,y-6,12,12);
        }
      }
      ctx.globalAlpha=1;
    }
    function resize(){
      width=parent.clientWidth; height=parent.clientHeight;
      const ratio=Math.min(2,window.devicePixelRatio||1);
      canvas.width=Math.round(width*ratio); canvas.height=Math.round(height*ratio);
      ctx.setTransform(ratio,0,0,ratio,0,0); draw();
    }
    function tick(now){
      if(now-last>=40){
        if(last)elapsed+=Math.min(100,now-last);
        last=now; draw();
      }
      frame=requestAnimationFrame(tick);
    }
    function update(){
      cancelAnimationFrame(frame); last=0;
      const control=parent.querySelector("#field-pause");
      if(control)control.hidden=reduce.matches;
      if(!paused&&!document.hidden&&!reduce.matches)frame=requestAnimationFrame(tick);
    }
    const observer=new ResizeObserver(resize);
    observer.observe(parent); resize();
    reduce.addEventListener("change",update);
    document.addEventListener("visibilitychange",update);
    update();
    return {
      pause(value){paused=value;update();},
      destroy(){
        cancelAnimationFrame(frame); observer.disconnect();
        reduce.removeEventListener("change",update);
        document.removeEventListener("visibilitychange",update);
        canvas.remove();
      }
    };
  }
};

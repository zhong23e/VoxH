import sys, pathlib,shutil
sys.path.insert(0,"ortlib")
import onnxruntime as ort
for m in sys.argv[1:]:
 p=pathlib.Path(m)
 out=pathlib.Path(m+"opt");out.mkdir(exist_ok=True);shutil.copy(p/"tokens.txt",out)
 for f in p.glob("*.onnx"):
  so=ort.SessionOptions()
  so.intra_op_num_threads=1
  so.inter_op_num_threads=1
  so.graph_optimization_level=ort.GraphOptimizationLevel.ORT_ENABLE_EXTENDED
  so.optimized_model_filepath=str(out/f.name)
  session=ort.InferenceSession(str(f),so,providers=['CPUExecutionProvider'])
  print(m,f,ort.__version__,len(session.get_modelmeta().custom_metadata_map),flush=True)
  del session

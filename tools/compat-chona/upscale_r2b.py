from PIL import Image
im=Image.open(r"E:\Downloads\DeepSeek\gtbox-compat-20261221\library5\evidence\chona-h18732-r2b\03-t28-game.png").convert("RGB")
im.resize((im.width*2, im.height*2), Image.LANCZOS).save(r"E:\Downloads\DeepSeek\GTBox\tools\compat-chona\evidence\r2b-t28-game-2x.png")

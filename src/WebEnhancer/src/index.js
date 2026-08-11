(() => {
  "use strict";

//---------------------------------------------------------------------
//
// QR Code Generator for JavaScript
//
// Copyright (c) 2009 Kazuhiko Arase
//
// URL: http://www.d-project.com/
//
// Licensed under the MIT license:
//  http://www.opensource.org/licenses/mit-license.php
//
// The word 'QR Code' is registered trademark of
// DENSO WAVE INCORPORATED
//  http://www.denso-wave.com/qrcode/faqpatent-e.html
//
//---------------------------------------------------------------------

var qrcode = function() {

  //---------------------------------------------------------------------
  // qrcode
  //---------------------------------------------------------------------

  /**
   * qrcode
   * @param typeNumber 1 to 40
   * @param errorCorrectionLevel 'L','M','Q','H'
   */
  var qrcode = function(typeNumber, errorCorrectionLevel) {

    var PAD0 = 0xEC;
    var PAD1 = 0x11;

    var _typeNumber = typeNumber;
    var _errorCorrectionLevel = QRErrorCorrectionLevel[errorCorrectionLevel];
    var _modules = null;
    var _moduleCount = 0;
    var _dataCache = null;
    var _dataList = [];

    var _this = {};

    var makeImpl = function(test, maskPattern) {

      _moduleCount = _typeNumber * 4 + 17;
      _modules = function(moduleCount) {
        var modules = new Array(moduleCount);
        for (var row = 0; row < moduleCount; row += 1) {
          modules[row] = new Array(moduleCount);
          for (var col = 0; col < moduleCount; col += 1) {
            modules[row][col] = null;
          }
        }
        return modules;
      }(_moduleCount);

      setupPositionProbePattern(0, 0);
      setupPositionProbePattern(_moduleCount - 7, 0);
      setupPositionProbePattern(0, _moduleCount - 7);
      setupPositionAdjustPattern();
      setupTimingPattern();
      setupTypeInfo(test, maskPattern);

      if (_typeNumber >= 7) {
        setupTypeNumber(test);
      }

      if (_dataCache == null) {
        _dataCache = createData(_typeNumber, _errorCorrectionLevel, _dataList);
      }

      mapData(_dataCache, maskPattern);
    };

    var setupPositionProbePattern = function(row, col) {

      for (var r = -1; r <= 7; r += 1) {

        if (row + r <= -1 || _moduleCount <= row + r) continue;

        for (var c = -1; c <= 7; c += 1) {

          if (col + c <= -1 || _moduleCount <= col + c) continue;

          if ( (0 <= r && r <= 6 && (c == 0 || c == 6) )
              || (0 <= c && c <= 6 && (r == 0 || r == 6) )
              || (2 <= r && r <= 4 && 2 <= c && c <= 4) ) {
            _modules[row + r][col + c] = true;
          } else {
            _modules[row + r][col + c] = false;
          }
        }
      }
    };

    var getBestMaskPattern = function() {

      var minLostPoint = 0;
      var pattern = 0;

      for (var i = 0; i < 8; i += 1) {

        makeImpl(true, i);

        var lostPoint = QRUtil.getLostPoint(_this);

        if (i == 0 || minLostPoint > lostPoint) {
          minLostPoint = lostPoint;
          pattern = i;
        }
      }

      return pattern;
    };

    var setupTimingPattern = function() {

      for (var r = 8; r < _moduleCount - 8; r += 1) {
        if (_modules[r][6] != null) {
          continue;
        }
        _modules[r][6] = (r % 2 == 0);
      }

      for (var c = 8; c < _moduleCount - 8; c += 1) {
        if (_modules[6][c] != null) {
          continue;
        }
        _modules[6][c] = (c % 2 == 0);
      }
    };

    var setupPositionAdjustPattern = function() {

      var pos = QRUtil.getPatternPosition(_typeNumber);

      for (var i = 0; i < pos.length; i += 1) {

        for (var j = 0; j < pos.length; j += 1) {

          var row = pos[i];
          var col = pos[j];

          if (_modules[row][col] != null) {
            continue;
          }

          for (var r = -2; r <= 2; r += 1) {

            for (var c = -2; c <= 2; c += 1) {

              if (r == -2 || r == 2 || c == -2 || c == 2
                  || (r == 0 && c == 0) ) {
                _modules[row + r][col + c] = true;
              } else {
                _modules[row + r][col + c] = false;
              }
            }
          }
        }
      }
    };

    var setupTypeNumber = function(test) {

      var bits = QRUtil.getBCHTypeNumber(_typeNumber);

      for (var i = 0; i < 18; i += 1) {
        var mod = (!test && ( (bits >> i) & 1) == 1);
        _modules[Math.floor(i / 3)][i % 3 + _moduleCount - 8 - 3] = mod;
      }

      for (var i = 0; i < 18; i += 1) {
        var mod = (!test && ( (bits >> i) & 1) == 1);
        _modules[i % 3 + _moduleCount - 8 - 3][Math.floor(i / 3)] = mod;
      }
    };

    var setupTypeInfo = function(test, maskPattern) {

      var data = (_errorCorrectionLevel << 3) | maskPattern;
      var bits = QRUtil.getBCHTypeInfo(data);

      // vertical
      for (var i = 0; i < 15; i += 1) {

        var mod = (!test && ( (bits >> i) & 1) == 1);

        if (i < 6) {
          _modules[i][8] = mod;
        } else if (i < 8) {
          _modules[i + 1][8] = mod;
        } else {
          _modules[_moduleCount - 15 + i][8] = mod;
        }
      }

      // horizontal
      for (var i = 0; i < 15; i += 1) {

        var mod = (!test && ( (bits >> i) & 1) == 1);

        if (i < 8) {
          _modules[8][_moduleCount - i - 1] = mod;
        } else if (i < 9) {
          _modules[8][15 - i - 1 + 1] = mod;
        } else {
          _modules[8][15 - i - 1] = mod;
        }
      }

      // fixed module
      _modules[_moduleCount - 8][8] = (!test);
    };

    var mapData = function(data, maskPattern) {

      var inc = -1;
      var row = _moduleCount - 1;
      var bitIndex = 7;
      var byteIndex = 0;
      var maskFunc = QRUtil.getMaskFunction(maskPattern);

      for (var col = _moduleCount - 1; col > 0; col -= 2) {

        if (col == 6) col -= 1;

        while (true) {

          for (var c = 0; c < 2; c += 1) {

            if (_modules[row][col - c] == null) {

              var dark = false;

              if (byteIndex < data.length) {
                dark = ( ( (data[byteIndex] >>> bitIndex) & 1) == 1);
              }

              var mask = maskFunc(row, col - c);

              if (mask) {
                dark = !dark;
              }

              _modules[row][col - c] = dark;
              bitIndex -= 1;

              if (bitIndex == -1) {
                byteIndex += 1;
                bitIndex = 7;
              }
            }
          }

          row += inc;

          if (row < 0 || _moduleCount <= row) {
            row -= inc;
            inc = -inc;
            break;
          }
        }
      }
    };

    var createBytes = function(buffer, rsBlocks) {

      var offset = 0;

      var maxDcCount = 0;
      var maxEcCount = 0;

      var dcdata = new Array(rsBlocks.length);
      var ecdata = new Array(rsBlocks.length);

      for (var r = 0; r < rsBlocks.length; r += 1) {

        var dcCount = rsBlocks[r].dataCount;
        var ecCount = rsBlocks[r].totalCount - dcCount;

        maxDcCount = Math.max(maxDcCount, dcCount);
        maxEcCount = Math.max(maxEcCount, ecCount);

        dcdata[r] = new Array(dcCount);

        for (var i = 0; i < dcdata[r].length; i += 1) {
          dcdata[r][i] = 0xff & buffer.getBuffer()[i + offset];
        }
        offset += dcCount;

        var rsPoly = QRUtil.getErrorCorrectPolynomial(ecCount);
        var rawPoly = qrPolynomial(dcdata[r], rsPoly.getLength() - 1);

        var modPoly = rawPoly.mod(rsPoly);
        ecdata[r] = new Array(rsPoly.getLength() - 1);
        for (var i = 0; i < ecdata[r].length; i += 1) {
          var modIndex = i + modPoly.getLength() - ecdata[r].length;
          ecdata[r][i] = (modIndex >= 0)? modPoly.getAt(modIndex) : 0;
        }
      }

      var totalCodeCount = 0;
      for (var i = 0; i < rsBlocks.length; i += 1) {
        totalCodeCount += rsBlocks[i].totalCount;
      }

      var data = new Array(totalCodeCount);
      var index = 0;

      for (var i = 0; i < maxDcCount; i += 1) {
        for (var r = 0; r < rsBlocks.length; r += 1) {
          if (i < dcdata[r].length) {
            data[index] = dcdata[r][i];
            index += 1;
          }
        }
      }

      for (var i = 0; i < maxEcCount; i += 1) {
        for (var r = 0; r < rsBlocks.length; r += 1) {
          if (i < ecdata[r].length) {
            data[index] = ecdata[r][i];
            index += 1;
          }
        }
      }

      return data;
    };

    var createData = function(typeNumber, errorCorrectionLevel, dataList) {

      var rsBlocks = QRRSBlock.getRSBlocks(typeNumber, errorCorrectionLevel);

      var buffer = qrBitBuffer();

      for (var i = 0; i < dataList.length; i += 1) {
        var data = dataList[i];
        buffer.put(data.getMode(), 4);
        buffer.put(data.getLength(), QRUtil.getLengthInBits(data.getMode(), typeNumber) );
        data.write(buffer);
      }

      // calc num max data.
      var totalDataCount = 0;
      for (var i = 0; i < rsBlocks.length; i += 1) {
        totalDataCount += rsBlocks[i].dataCount;
      }

      if (buffer.getLengthInBits() > totalDataCount * 8) {
        throw 'code length overflow. ('
          + buffer.getLengthInBits()
          + '>'
          + totalDataCount * 8
          + ')';
      }

      // end code
      if (buffer.getLengthInBits() + 4 <= totalDataCount * 8) {
        buffer.put(0, 4);
      }

      // padding
      while (buffer.getLengthInBits() % 8 != 0) {
        buffer.putBit(false);
      }

      // padding
      while (true) {

        if (buffer.getLengthInBits() >= totalDataCount * 8) {
          break;
        }
        buffer.put(PAD0, 8);

        if (buffer.getLengthInBits() >= totalDataCount * 8) {
          break;
        }
        buffer.put(PAD1, 8);
      }

      return createBytes(buffer, rsBlocks);
    };

    _this.addData = function(data, mode) {

      mode = mode || 'Byte';

      var newData = null;

      switch(mode) {
      case 'Numeric' :
        newData = qrNumber(data);
        break;
      case 'Alphanumeric' :
        newData = qrAlphaNum(data);
        break;
      case 'Byte' :
        newData = qr8BitByte(data);
        break;
      case 'Kanji' :
        newData = qrKanji(data);
        break;
      default :
        throw 'mode:' + mode;
      }

      _dataList.push(newData);
      _dataCache = null;
    };

    _this.isDark = function(row, col) {
      if (row < 0 || _moduleCount <= row || col < 0 || _moduleCount <= col) {
        throw row + ',' + col;
      }
      return _modules[row][col];
    };

    _this.getModuleCount = function() {
      return _moduleCount;
    };

    _this.make = function() {
      if (_typeNumber < 1) {
        var typeNumber = 1;

        for (; typeNumber < 40; typeNumber++) {
          var rsBlocks = QRRSBlock.getRSBlocks(typeNumber, _errorCorrectionLevel);
          var buffer = qrBitBuffer();

          for (var i = 0; i < _dataList.length; i++) {
            var data = _dataList[i];
            buffer.put(data.getMode(), 4);
            buffer.put(data.getLength(), QRUtil.getLengthInBits(data.getMode(), typeNumber) );
            data.write(buffer);
          }

          var totalDataCount = 0;
          for (var i = 0; i < rsBlocks.length; i++) {
            totalDataCount += rsBlocks[i].dataCount;
          }

          if (buffer.getLengthInBits() <= totalDataCount * 8) {
            break;
          }
        }

        _typeNumber = typeNumber;
      }

      makeImpl(false, getBestMaskPattern() );
    };

    _this.createTableTag = function(cellSize, margin) {

      cellSize = cellSize || 2;
      margin = (typeof margin == 'undefined')? cellSize * 4 : margin;

      var qrHtml = '';

      qrHtml += '<table style="';
      qrHtml += ' border-width: 0px; border-style: none;';
      qrHtml += ' border-collapse: collapse;';
      qrHtml += ' padding: 0px; margin: ' + margin + 'px;';
      qrHtml += '">';
      qrHtml += '<tbody>';

      for (var r = 0; r < _this.getModuleCount(); r += 1) {

        qrHtml += '<tr>';

        for (var c = 0; c < _this.getModuleCount(); c += 1) {
          qrHtml += '<td style="';
          qrHtml += ' border-width: 0px; border-style: none;';
          qrHtml += ' border-collapse: collapse;';
          qrHtml += ' padding: 0px; margin: 0px;';
          qrHtml += ' width: ' + cellSize + 'px;';
          qrHtml += ' height: ' + cellSize + 'px;';
          qrHtml += ' background-color: ';
          qrHtml += _this.isDark(r, c)? '#000000' : '#ffffff';
          qrHtml += ';';
          qrHtml += '"/>';
        }

        qrHtml += '</tr>';
      }

      qrHtml += '</tbody>';
      qrHtml += '</table>';

      return qrHtml;
    };

    _this.createSvgTag = function(cellSize, margin, alt, title) {

      var opts = {};
      if (typeof arguments[0] == 'object') {
        // Called by options.
        opts = arguments[0];
        // overwrite cellSize and margin.
        cellSize = opts.cellSize;
        margin = opts.margin;
        alt = opts.alt;
        title = opts.title;
      }

      cellSize = cellSize || 2;
      margin = (typeof margin == 'undefined')? cellSize * 4 : margin;

      // Compose alt property surrogate
      alt = (typeof alt === 'string') ? {text: alt} : alt || {};
      alt.text = alt.text || null;
      alt.id = (alt.text) ? alt.id || 'qrcode-description' : null;

      // Compose title property surrogate
      title = (typeof title === 'string') ? {text: title} : title || {};
      title.text = title.text || null;
      title.id = (title.text) ? title.id || 'qrcode-title' : null;

      var size = _this.getModuleCount() * cellSize + margin * 2;
      var c, mc, r, mr, qrSvg='', rect;

      rect = 'l' + cellSize + ',0 0,' + cellSize +
        ' -' + cellSize + ',0 0,-' + cellSize + 'z ';

      qrSvg += '<svg version="1.1" xmlns="http://www.w3.org/2000/svg"';
      qrSvg += !opts.scalable ? ' width="' + size + 'px" height="' + size + 'px"' : '';
      qrSvg += ' viewBox="0 0 ' + size + ' ' + size + '" ';
      qrSvg += ' preserveAspectRatio="xMinYMin meet"';
      qrSvg += (title.text || alt.text) ? ' role="img" aria-labelledby="' +
          escapeXml([title.id, alt.id].join(' ').trim() ) + '"' : '';
      qrSvg += '>';
      qrSvg += (title.text) ? '<title id="' + escapeXml(title.id) + '">' +
          escapeXml(title.text) + '</title>' : '';
      qrSvg += (alt.text) ? '<description id="' + escapeXml(alt.id) + '">' +
          escapeXml(alt.text) + '</description>' : '';
      qrSvg += '<rect width="100%" height="100%" fill="white" cx="0" cy="0"/>';
      qrSvg += '<path d="';

      for (r = 0; r < _this.getModuleCount(); r += 1) {
        mr = r * cellSize + margin;
        for (c = 0; c < _this.getModuleCount(); c += 1) {
          if (_this.isDark(r, c) ) {
            mc = c*cellSize+margin;
            qrSvg += 'M' + mc + ',' + mr + rect;
          }
        }
      }

      qrSvg += '" stroke="transparent" fill="black"/>';
      qrSvg += '</svg>';

      return qrSvg;
    };

    _this.createDataURL = function(cellSize, margin) {

      cellSize = cellSize || 2;
      margin = (typeof margin == 'undefined')? cellSize * 4 : margin;

      var size = _this.getModuleCount() * cellSize + margin * 2;
      var min = margin;
      var max = size - margin;

      return createDataURL(size, size, function(x, y) {
        if (min <= x && x < max && min <= y && y < max) {
          var c = Math.floor( (x - min) / cellSize);
          var r = Math.floor( (y - min) / cellSize);
          return _this.isDark(r, c)? 0 : 1;
        } else {
          return 1;
        }
      } );
    };

    _this.createImgTag = function(cellSize, margin, alt) {

      cellSize = cellSize || 2;
      margin = (typeof margin == 'undefined')? cellSize * 4 : margin;

      var size = _this.getModuleCount() * cellSize + margin * 2;

      var img = '';
      img += '<img';
      img += '\u0020src="';
      img += _this.createDataURL(cellSize, margin);
      img += '"';
      img += '\u0020width="';
      img += size;
      img += '"';
      img += '\u0020height="';
      img += size;
      img += '"';
      if (alt) {
        img += '\u0020alt="';
        img += escapeXml(alt);
        img += '"';
      }
      img += '/>';

      return img;
    };

    var escapeXml = function(s) {
      var escaped = '';
      for (var i = 0; i < s.length; i += 1) {
        var c = s.charAt(i);
        switch(c) {
        case '<': escaped += '&lt;'; break;
        case '>': escaped += '&gt;'; break;
        case '&': escaped += '&amp;'; break;
        case '"': escaped += '&quot;'; break;
        default : escaped += c; break;
        }
      }
      return escaped;
    };

    var _createHalfASCII = function(margin) {
      var cellSize = 1;
      margin = (typeof margin == 'undefined')? cellSize * 2 : margin;

      var size = _this.getModuleCount() * cellSize + margin * 2;
      var min = margin;
      var max = size - margin;

      var y, x, r1, r2, p;

      var blocks = {
        '██': '█',
        '█ ': '▀',
        ' █': '▄',
        '  ': ' '
      };

      var blocksLastLineNoMargin = {
        '██': '▀',
        '█ ': '▀',
        ' █': ' ',
        '  ': ' '
      };

      var ascii = '';
      for (y = 0; y < size; y += 2) {
        r1 = Math.floor((y - min) / cellSize);
        r2 = Math.floor((y + 1 - min) / cellSize);
        for (x = 0; x < size; x += 1) {
          p = '█';

          if (min <= x && x < max && min <= y && y < max && _this.isDark(r1, Math.floor((x - min) / cellSize))) {
            p = ' ';
          }

          if (min <= x && x < max && min <= y+1 && y+1 < max && _this.isDark(r2, Math.floor((x - min) / cellSize))) {
            p += ' ';
          }
          else {
            p += '█';
          }

          // Output 2 characters per pixel, to create full square. 1 character per pixels gives only half width of square.
          ascii += (margin < 1 && y+1 >= max) ? blocksLastLineNoMargin[p] : blocks[p];
        }

        ascii += '\n';
      }

      if (size % 2 && margin > 0) {
        return ascii.substring(0, ascii.length - size - 1) + Array(size+1).join('▀');
      }

      return ascii.substring(0, ascii.length-1);
    };

    _this.createASCII = function(cellSize, margin) {
      cellSize = cellSize || 1;

      if (cellSize < 2) {
        return _createHalfASCII(margin);
      }

      cellSize -= 1;
      margin = (typeof margin == 'undefined')? cellSize * 2 : margin;

      var size = _this.getModuleCount() * cellSize + margin * 2;
      var min = margin;
      var max = size - margin;

      var y, x, r, p;

      var white = Array(cellSize+1).join('██');
      var black = Array(cellSize+1).join('  ');

      var ascii = '';
      var line = '';
      for (y = 0; y < size; y += 1) {
        r = Math.floor( (y - min) / cellSize);
        line = '';
        for (x = 0; x < size; x += 1) {
          p = 1;

          if (min <= x && x < max && min <= y && y < max && _this.isDark(r, Math.floor((x - min) / cellSize))) {
            p = 0;
          }

          // Output 2 characters per pixel, to create full square. 1 character per pixels gives only half width of square.
          line += p ? white : black;
        }

        for (r = 0; r < cellSize; r += 1) {
          ascii += line + '\n';
        }
      }

      return ascii.substring(0, ascii.length-1);
    };

    _this.renderTo2dContext = function(context, cellSize) {
      cellSize = cellSize || 2;
      var length = _this.getModuleCount();
      for (var row = 0; row < length; row++) {
        for (var col = 0; col < length; col++) {
          context.fillStyle = _this.isDark(row, col) ? 'black' : 'white';
          context.fillRect(col * cellSize, row * cellSize, cellSize, cellSize);
        }
      }
    }

    return _this;
  };

  //---------------------------------------------------------------------
  // qrcode.stringToBytes
  //---------------------------------------------------------------------

  qrcode.stringToBytesFuncs = {
    'default' : function(s) {
      var bytes = [];
      for (var i = 0; i < s.length; i += 1) {
        var c = s.charCodeAt(i);
        bytes.push(c & 0xff);
      }
      return bytes;
    }
  };

  qrcode.stringToBytes = qrcode.stringToBytesFuncs['default'];

  //---------------------------------------------------------------------
  // qrcode.createStringToBytes
  //---------------------------------------------------------------------

  /**
   * @param unicodeData base64 string of byte array.
   * [16bit Unicode],[16bit Bytes], ...
   * @param numChars
   */
  qrcode.createStringToBytes = function(unicodeData, numChars) {

    // create conversion map.

    var unicodeMap = function() {

      var bin = base64DecodeInputStream(unicodeData);
      var read = function() {
        var b = bin.read();
        if (b == -1) throw 'eof';
        return b;
      };

      var count = 0;
      var unicodeMap = {};
      while (true) {
        var b0 = bin.read();
        if (b0 == -1) break;
        var b1 = read();
        var b2 = read();
        var b3 = read();
        var k = String.fromCharCode( (b0 << 8) | b1);
        var v = (b2 << 8) | b3;
        unicodeMap[k] = v;
        count += 1;
      }
      if (count != numChars) {
        throw count + ' != ' + numChars;
      }

      return unicodeMap;
    }();

    var unknownChar = '?'.charCodeAt(0);

    return function(s) {
      var bytes = [];
      for (var i = 0; i < s.length; i += 1) {
        var c = s.charCodeAt(i);
        if (c < 128) {
          bytes.push(c);
        } else {
          var b = unicodeMap[s.charAt(i)];
          if (typeof b == 'number') {
            if ( (b & 0xff) == b) {
              // 1byte
              bytes.push(b);
            } else {
              // 2bytes
              bytes.push(b >>> 8);
              bytes.push(b & 0xff);
            }
          } else {
            bytes.push(unknownChar);
          }
        }
      }
      return bytes;
    };
  };

  //---------------------------------------------------------------------
  // QRMode
  //---------------------------------------------------------------------

  var QRMode = {
    MODE_NUMBER :    1 << 0,
    MODE_ALPHA_NUM : 1 << 1,
    MODE_8BIT_BYTE : 1 << 2,
    MODE_KANJI :     1 << 3
  };

  //---------------------------------------------------------------------
  // QRErrorCorrectionLevel
  //---------------------------------------------------------------------

  var QRErrorCorrectionLevel = {
    L : 1,
    M : 0,
    Q : 3,
    H : 2
  };

  //---------------------------------------------------------------------
  // QRMaskPattern
  //---------------------------------------------------------------------

  var QRMaskPattern = {
    PATTERN000 : 0,
    PATTERN001 : 1,
    PATTERN010 : 2,
    PATTERN011 : 3,
    PATTERN100 : 4,
    PATTERN101 : 5,
    PATTERN110 : 6,
    PATTERN111 : 7
  };

  //---------------------------------------------------------------------
  // QRUtil
  //---------------------------------------------------------------------

  var QRUtil = function() {

    var PATTERN_POSITION_TABLE = [
      [],
      [6, 18],
      [6, 22],
      [6, 26],
      [6, 30],
      [6, 34],
      [6, 22, 38],
      [6, 24, 42],
      [6, 26, 46],
      [6, 28, 50],
      [6, 30, 54],
      [6, 32, 58],
      [6, 34, 62],
      [6, 26, 46, 66],
      [6, 26, 48, 70],
      [6, 26, 50, 74],
      [6, 30, 54, 78],
      [6, 30, 56, 82],
      [6, 30, 58, 86],
      [6, 34, 62, 90],
      [6, 28, 50, 72, 94],
      [6, 26, 50, 74, 98],
      [6, 30, 54, 78, 102],
      [6, 28, 54, 80, 106],
      [6, 32, 58, 84, 110],
      [6, 30, 58, 86, 114],
      [6, 34, 62, 90, 118],
      [6, 26, 50, 74, 98, 122],
      [6, 30, 54, 78, 102, 126],
      [6, 26, 52, 78, 104, 130],
      [6, 30, 56, 82, 108, 134],
      [6, 34, 60, 86, 112, 138],
      [6, 30, 58, 86, 114, 142],
      [6, 34, 62, 90, 118, 146],
      [6, 30, 54, 78, 102, 126, 150],
      [6, 24, 50, 76, 102, 128, 154],
      [6, 28, 54, 80, 106, 132, 158],
      [6, 32, 58, 84, 110, 136, 162],
      [6, 26, 54, 82, 110, 138, 166],
      [6, 30, 58, 86, 114, 142, 170]
    ];
    var G15 = (1 << 10) | (1 << 8) | (1 << 5) | (1 << 4) | (1 << 2) | (1 << 1) | (1 << 0);
    var G18 = (1 << 12) | (1 << 11) | (1 << 10) | (1 << 9) | (1 << 8) | (1 << 5) | (1 << 2) | (1 << 0);
    var G15_MASK = (1 << 14) | (1 << 12) | (1 << 10) | (1 << 4) | (1 << 1);

    var _this = {};

    var getBCHDigit = function(data) {
      var digit = 0;
      while (data != 0) {
        digit += 1;
        data >>>= 1;
      }
      return digit;
    };

    _this.getBCHTypeInfo = function(data) {
      var d = data << 10;
      while (getBCHDigit(d) - getBCHDigit(G15) >= 0) {
        d ^= (G15 << (getBCHDigit(d) - getBCHDigit(G15) ) );
      }
      return ( (data << 10) | d) ^ G15_MASK;
    };

    _this.getBCHTypeNumber = function(data) {
      var d = data << 12;
      while (getBCHDigit(d) - getBCHDigit(G18) >= 0) {
        d ^= (G18 << (getBCHDigit(d) - getBCHDigit(G18) ) );
      }
      return (data << 12) | d;
    };

    _this.getPatternPosition = function(typeNumber) {
      return PATTERN_POSITION_TABLE[typeNumber - 1];
    };

    _this.getMaskFunction = function(maskPattern) {

      switch (maskPattern) {

      case QRMaskPattern.PATTERN000 :
        return function(i, j) { return (i + j) % 2 == 0; };
      case QRMaskPattern.PATTERN001 :
        return function(i, j) { return i % 2 == 0; };
      case QRMaskPattern.PATTERN010 :
        return function(i, j) { return j % 3 == 0; };
      case QRMaskPattern.PATTERN011 :
        return function(i, j) { return (i + j) % 3 == 0; };
      case QRMaskPattern.PATTERN100 :
        return function(i, j) { return (Math.floor(i / 2) + Math.floor(j / 3) ) % 2 == 0; };
      case QRMaskPattern.PATTERN101 :
        return function(i, j) { return (i * j) % 2 + (i * j) % 3 == 0; };
      case QRMaskPattern.PATTERN110 :
        return function(i, j) { return ( (i * j) % 2 + (i * j) % 3) % 2 == 0; };
      case QRMaskPattern.PATTERN111 :
        return function(i, j) { return ( (i * j) % 3 + (i + j) % 2) % 2 == 0; };

      default :
        throw 'bad maskPattern:' + maskPattern;
      }
    };

    _this.getErrorCorrectPolynomial = function(errorCorrectLength) {
      var a = qrPolynomial([1], 0);
      for (var i = 0; i < errorCorrectLength; i += 1) {
        a = a.multiply(qrPolynomial([1, QRMath.gexp(i)], 0) );
      }
      return a;
    };

    _this.getLengthInBits = function(mode, type) {

      if (1 <= type && type < 10) {

        // 1 - 9

        switch(mode) {
        case QRMode.MODE_NUMBER    : return 10;
        case QRMode.MODE_ALPHA_NUM : return 9;
        case QRMode.MODE_8BIT_BYTE : return 8;
        case QRMode.MODE_KANJI     : return 8;
        default :
          throw 'mode:' + mode;
        }

      } else if (type < 27) {

        // 10 - 26

        switch(mode) {
        case QRMode.MODE_NUMBER    : return 12;
        case QRMode.MODE_ALPHA_NUM : return 11;
        case QRMode.MODE_8BIT_BYTE : return 16;
        case QRMode.MODE_KANJI     : return 10;
        default :
          throw 'mode:' + mode;
        }

      } else if (type < 41) {

        // 27 - 40

        switch(mode) {
        case QRMode.MODE_NUMBER    : return 14;
        case QRMode.MODE_ALPHA_NUM : return 13;
        case QRMode.MODE_8BIT_BYTE : return 16;
        case QRMode.MODE_KANJI     : return 12;
        default :
          throw 'mode:' + mode;
        }

      } else {
        throw 'type:' + type;
      }
    };

    _this.getLostPoint = function(qrcode) {

      var moduleCount = qrcode.getModuleCount();

      var lostPoint = 0;

      // LEVEL1

      for (var row = 0; row < moduleCount; row += 1) {
        for (var col = 0; col < moduleCount; col += 1) {

          var sameCount = 0;
          var dark = qrcode.isDark(row, col);

          for (var r = -1; r <= 1; r += 1) {

            if (row + r < 0 || moduleCount <= row + r) {
              continue;
            }

            for (var c = -1; c <= 1; c += 1) {

              if (col + c < 0 || moduleCount <= col + c) {
                continue;
              }

              if (r == 0 && c == 0) {
                continue;
              }

              if (dark == qrcode.isDark(row + r, col + c) ) {
                sameCount += 1;
              }
            }
          }

          if (sameCount > 5) {
            lostPoint += (3 + sameCount - 5);
          }
        }
      };

      // LEVEL2

      for (var row = 0; row < moduleCount - 1; row += 1) {
        for (var col = 0; col < moduleCount - 1; col += 1) {
          var count = 0;
          if (qrcode.isDark(row, col) ) count += 1;
          if (qrcode.isDark(row + 1, col) ) count += 1;
          if (qrcode.isDark(row, col + 1) ) count += 1;
          if (qrcode.isDark(row + 1, col + 1) ) count += 1;
          if (count == 0 || count == 4) {
            lostPoint += 3;
          }
        }
      }

      // LEVEL3

      for (var row = 0; row < moduleCount; row += 1) {
        for (var col = 0; col < moduleCount - 6; col += 1) {
          if (qrcode.isDark(row, col)
              && !qrcode.isDark(row, col + 1)
              &&  qrcode.isDark(row, col + 2)
              &&  qrcode.isDark(row, col + 3)
              &&  qrcode.isDark(row, col + 4)
              && !qrcode.isDark(row, col + 5)
              &&  qrcode.isDark(row, col + 6) ) {
            lostPoint += 40;
          }
        }
      }

      for (var col = 0; col < moduleCount; col += 1) {
        for (var row = 0; row < moduleCount - 6; row += 1) {
          if (qrcode.isDark(row, col)
              && !qrcode.isDark(row + 1, col)
              &&  qrcode.isDark(row + 2, col)
              &&  qrcode.isDark(row + 3, col)
              &&  qrcode.isDark(row + 4, col)
              && !qrcode.isDark(row + 5, col)
              &&  qrcode.isDark(row + 6, col) ) {
            lostPoint += 40;
          }
        }
      }

      // LEVEL4

      var darkCount = 0;

      for (var col = 0; col < moduleCount; col += 1) {
        for (var row = 0; row < moduleCount; row += 1) {
          if (qrcode.isDark(row, col) ) {
            darkCount += 1;
          }
        }
      }

      var ratio = Math.abs(100 * darkCount / moduleCount / moduleCount - 50) / 5;
      lostPoint += ratio * 10;

      return lostPoint;
    };

    return _this;
  }();

  //---------------------------------------------------------------------
  // QRMath
  //---------------------------------------------------------------------

  var QRMath = function() {

    var EXP_TABLE = new Array(256);
    var LOG_TABLE = new Array(256);

    // initialize tables
    for (var i = 0; i < 8; i += 1) {
      EXP_TABLE[i] = 1 << i;
    }
    for (var i = 8; i < 256; i += 1) {
      EXP_TABLE[i] = EXP_TABLE[i - 4]
        ^ EXP_TABLE[i - 5]
        ^ EXP_TABLE[i - 6]
        ^ EXP_TABLE[i - 8];
    }
    for (var i = 0; i < 255; i += 1) {
      LOG_TABLE[EXP_TABLE[i] ] = i;
    }

    var _this = {};

    _this.glog = function(n) {

      if (n < 1) {
        throw 'glog(' + n + ')';
      }

      return LOG_TABLE[n];
    };

    _this.gexp = function(n) {

      while (n < 0) {
        n += 255;
      }

      while (n >= 256) {
        n -= 255;
      }

      return EXP_TABLE[n];
    };

    return _this;
  }();

  //---------------------------------------------------------------------
  // qrPolynomial
  //---------------------------------------------------------------------

  function qrPolynomial(num, shift) {

    if (typeof num.length == 'undefined') {
      throw num.length + '/' + shift;
    }

    var _num = function() {
      var offset = 0;
      while (offset < num.length && num[offset] == 0) {
        offset += 1;
      }
      var _num = new Array(num.length - offset + shift);
      for (var i = 0; i < num.length - offset; i += 1) {
        _num[i] = num[i + offset];
      }
      return _num;
    }();

    var _this = {};

    _this.getAt = function(index) {
      return _num[index];
    };

    _this.getLength = function() {
      return _num.length;
    };

    _this.multiply = function(e) {

      var num = new Array(_this.getLength() + e.getLength() - 1);

      for (var i = 0; i < _this.getLength(); i += 1) {
        for (var j = 0; j < e.getLength(); j += 1) {
          num[i + j] ^= QRMath.gexp(QRMath.glog(_this.getAt(i) ) + QRMath.glog(e.getAt(j) ) );
        }
      }

      return qrPolynomial(num, 0);
    };

    _this.mod = function(e) {

      if (_this.getLength() - e.getLength() < 0) {
        return _this;
      }

      var ratio = QRMath.glog(_this.getAt(0) ) - QRMath.glog(e.getAt(0) );

      var num = new Array(_this.getLength() );
      for (var i = 0; i < _this.getLength(); i += 1) {
        num[i] = _this.getAt(i);
      }

      for (var i = 0; i < e.getLength(); i += 1) {
        num[i] ^= QRMath.gexp(QRMath.glog(e.getAt(i) ) + ratio);
      }

      // recursive call
      return qrPolynomial(num, 0).mod(e);
    };

    return _this;
  };

  //---------------------------------------------------------------------
  // QRRSBlock
  //---------------------------------------------------------------------

  var QRRSBlock = function() {

    var RS_BLOCK_TABLE = [

      // L
      // M
      // Q
      // H

      // 1
      [1, 26, 19],
      [1, 26, 16],
      [1, 26, 13],
      [1, 26, 9],

      // 2
      [1, 44, 34],
      [1, 44, 28],
      [1, 44, 22],
      [1, 44, 16],

      // 3
      [1, 70, 55],
      [1, 70, 44],
      [2, 35, 17],
      [2, 35, 13],

      // 4
      [1, 100, 80],
      [2, 50, 32],
      [2, 50, 24],
      [4, 25, 9],

      // 5
      [1, 134, 108],
      [2, 67, 43],
      [2, 33, 15, 2, 34, 16],
      [2, 33, 11, 2, 34, 12],

      // 6
      [2, 86, 68],
      [4, 43, 27],
      [4, 43, 19],
      [4, 43, 15],

      // 7
      [2, 98, 78],
      [4, 49, 31],
      [2, 32, 14, 4, 33, 15],
      [4, 39, 13, 1, 40, 14],

      // 8
      [2, 121, 97],
      [2, 60, 38, 2, 61, 39],
      [4, 40, 18, 2, 41, 19],
      [4, 40, 14, 2, 41, 15],

      // 9
      [2, 146, 116],
      [3, 58, 36, 2, 59, 37],
      [4, 36, 16, 4, 37, 17],
      [4, 36, 12, 4, 37, 13],

      // 10
      [2, 86, 68, 2, 87, 69],
      [4, 69, 43, 1, 70, 44],
      [6, 43, 19, 2, 44, 20],
      [6, 43, 15, 2, 44, 16],

      // 11
      [4, 101, 81],
      [1, 80, 50, 4, 81, 51],
      [4, 50, 22, 4, 51, 23],
      [3, 36, 12, 8, 37, 13],

      // 12
      [2, 116, 92, 2, 117, 93],
      [6, 58, 36, 2, 59, 37],
      [4, 46, 20, 6, 47, 21],
      [7, 42, 14, 4, 43, 15],

      // 13
      [4, 133, 107],
      [8, 59, 37, 1, 60, 38],
      [8, 44, 20, 4, 45, 21],
      [12, 33, 11, 4, 34, 12],

      // 14
      [3, 145, 115, 1, 146, 116],
      [4, 64, 40, 5, 65, 41],
      [11, 36, 16, 5, 37, 17],
      [11, 36, 12, 5, 37, 13],

      // 15
      [5, 109, 87, 1, 110, 88],
      [5, 65, 41, 5, 66, 42],
      [5, 54, 24, 7, 55, 25],
      [11, 36, 12, 7, 37, 13],

      // 16
      [5, 122, 98, 1, 123, 99],
      [7, 73, 45, 3, 74, 46],
      [15, 43, 19, 2, 44, 20],
      [3, 45, 15, 13, 46, 16],

      // 17
      [1, 135, 107, 5, 136, 108],
      [10, 74, 46, 1, 75, 47],
      [1, 50, 22, 15, 51, 23],
      [2, 42, 14, 17, 43, 15],

      // 18
      [5, 150, 120, 1, 151, 121],
      [9, 69, 43, 4, 70, 44],
      [17, 50, 22, 1, 51, 23],
      [2, 42, 14, 19, 43, 15],

      // 19
      [3, 141, 113, 4, 142, 114],
      [3, 70, 44, 11, 71, 45],
      [17, 47, 21, 4, 48, 22],
      [9, 39, 13, 16, 40, 14],

      // 20
      [3, 135, 107, 5, 136, 108],
      [3, 67, 41, 13, 68, 42],
      [15, 54, 24, 5, 55, 25],
      [15, 43, 15, 10, 44, 16],

      // 21
      [4, 144, 116, 4, 145, 117],
      [17, 68, 42],
      [17, 50, 22, 6, 51, 23],
      [19, 46, 16, 6, 47, 17],

      // 22
      [2, 139, 111, 7, 140, 112],
      [17, 74, 46],
      [7, 54, 24, 16, 55, 25],
      [34, 37, 13],

      // 23
      [4, 151, 121, 5, 152, 122],
      [4, 75, 47, 14, 76, 48],
      [11, 54, 24, 14, 55, 25],
      [16, 45, 15, 14, 46, 16],

      // 24
      [6, 147, 117, 4, 148, 118],
      [6, 73, 45, 14, 74, 46],
      [11, 54, 24, 16, 55, 25],
      [30, 46, 16, 2, 47, 17],

      // 25
      [8, 132, 106, 4, 133, 107],
      [8, 75, 47, 13, 76, 48],
      [7, 54, 24, 22, 55, 25],
      [22, 45, 15, 13, 46, 16],

      // 26
      [10, 142, 114, 2, 143, 115],
      [19, 74, 46, 4, 75, 47],
      [28, 50, 22, 6, 51, 23],
      [33, 46, 16, 4, 47, 17],

      // 27
      [8, 152, 122, 4, 153, 123],
      [22, 73, 45, 3, 74, 46],
      [8, 53, 23, 26, 54, 24],
      [12, 45, 15, 28, 46, 16],

      // 28
      [3, 147, 117, 10, 148, 118],
      [3, 73, 45, 23, 74, 46],
      [4, 54, 24, 31, 55, 25],
      [11, 45, 15, 31, 46, 16],

      // 29
      [7, 146, 116, 7, 147, 117],
      [21, 73, 45, 7, 74, 46],
      [1, 53, 23, 37, 54, 24],
      [19, 45, 15, 26, 46, 16],

      // 30
      [5, 145, 115, 10, 146, 116],
      [19, 75, 47, 10, 76, 48],
      [15, 54, 24, 25, 55, 25],
      [23, 45, 15, 25, 46, 16],

      // 31
      [13, 145, 115, 3, 146, 116],
      [2, 74, 46, 29, 75, 47],
      [42, 54, 24, 1, 55, 25],
      [23, 45, 15, 28, 46, 16],

      // 32
      [17, 145, 115],
      [10, 74, 46, 23, 75, 47],
      [10, 54, 24, 35, 55, 25],
      [19, 45, 15, 35, 46, 16],

      // 33
      [17, 145, 115, 1, 146, 116],
      [14, 74, 46, 21, 75, 47],
      [29, 54, 24, 19, 55, 25],
      [11, 45, 15, 46, 46, 16],

      // 34
      [13, 145, 115, 6, 146, 116],
      [14, 74, 46, 23, 75, 47],
      [44, 54, 24, 7, 55, 25],
      [59, 46, 16, 1, 47, 17],

      // 35
      [12, 151, 121, 7, 152, 122],
      [12, 75, 47, 26, 76, 48],
      [39, 54, 24, 14, 55, 25],
      [22, 45, 15, 41, 46, 16],

      // 36
      [6, 151, 121, 14, 152, 122],
      [6, 75, 47, 34, 76, 48],
      [46, 54, 24, 10, 55, 25],
      [2, 45, 15, 64, 46, 16],

      // 37
      [17, 152, 122, 4, 153, 123],
      [29, 74, 46, 14, 75, 47],
      [49, 54, 24, 10, 55, 25],
      [24, 45, 15, 46, 46, 16],

      // 38
      [4, 152, 122, 18, 153, 123],
      [13, 74, 46, 32, 75, 47],
      [48, 54, 24, 14, 55, 25],
      [42, 45, 15, 32, 46, 16],

      // 39
      [20, 147, 117, 4, 148, 118],
      [40, 75, 47, 7, 76, 48],
      [43, 54, 24, 22, 55, 25],
      [10, 45, 15, 67, 46, 16],

      // 40
      [19, 148, 118, 6, 149, 119],
      [18, 75, 47, 31, 76, 48],
      [34, 54, 24, 34, 55, 25],
      [20, 45, 15, 61, 46, 16]
    ];

    var qrRSBlock = function(totalCount, dataCount) {
      var _this = {};
      _this.totalCount = totalCount;
      _this.dataCount = dataCount;
      return _this;
    };

    var _this = {};

    var getRsBlockTable = function(typeNumber, errorCorrectionLevel) {

      switch(errorCorrectionLevel) {
      case QRErrorCorrectionLevel.L :
        return RS_BLOCK_TABLE[(typeNumber - 1) * 4 + 0];
      case QRErrorCorrectionLevel.M :
        return RS_BLOCK_TABLE[(typeNumber - 1) * 4 + 1];
      case QRErrorCorrectionLevel.Q :
        return RS_BLOCK_TABLE[(typeNumber - 1) * 4 + 2];
      case QRErrorCorrectionLevel.H :
        return RS_BLOCK_TABLE[(typeNumber - 1) * 4 + 3];
      default :
        return undefined;
      }
    };

    _this.getRSBlocks = function(typeNumber, errorCorrectionLevel) {

      var rsBlock = getRsBlockTable(typeNumber, errorCorrectionLevel);

      if (typeof rsBlock == 'undefined') {
        throw 'bad rs block @ typeNumber:' + typeNumber +
            '/errorCorrectionLevel:' + errorCorrectionLevel;
      }

      var length = rsBlock.length / 3;

      var list = [];

      for (var i = 0; i < length; i += 1) {

        var count = rsBlock[i * 3 + 0];
        var totalCount = rsBlock[i * 3 + 1];
        var dataCount = rsBlock[i * 3 + 2];

        for (var j = 0; j < count; j += 1) {
          list.push(qrRSBlock(totalCount, dataCount) );
        }
      }

      return list;
    };

    return _this;
  }();

  //---------------------------------------------------------------------
  // qrBitBuffer
  //---------------------------------------------------------------------

  var qrBitBuffer = function() {

    var _buffer = [];
    var _length = 0;

    var _this = {};

    _this.getBuffer = function() {
      return _buffer;
    };

    _this.getAt = function(index) {
      var bufIndex = Math.floor(index / 8);
      return ( (_buffer[bufIndex] >>> (7 - index % 8) ) & 1) == 1;
    };

    _this.put = function(num, length) {
      for (var i = 0; i < length; i += 1) {
        _this.putBit( ( (num >>> (length - i - 1) ) & 1) == 1);
      }
    };

    _this.getLengthInBits = function() {
      return _length;
    };

    _this.putBit = function(bit) {

      var bufIndex = Math.floor(_length / 8);
      if (_buffer.length <= bufIndex) {
        _buffer.push(0);
      }

      if (bit) {
        _buffer[bufIndex] |= (0x80 >>> (_length % 8) );
      }

      _length += 1;
    };

    return _this;
  };

  //---------------------------------------------------------------------
  // qrNumber
  //---------------------------------------------------------------------

  var qrNumber = function(data) {

    var _mode = QRMode.MODE_NUMBER;
    var _data = data;

    var _this = {};

    _this.getMode = function() {
      return _mode;
    };

    _this.getLength = function(buffer) {
      return _data.length;
    };

    _this.write = function(buffer) {

      var data = _data;

      var i = 0;

      while (i + 2 < data.length) {
        buffer.put(strToNum(data.substring(i, i + 3) ), 10);
        i += 3;
      }

      if (i < data.length) {
        if (data.length - i == 1) {
          buffer.put(strToNum(data.substring(i, i + 1) ), 4);
        } else if (data.length - i == 2) {
          buffer.put(strToNum(data.substring(i, i + 2) ), 7);
        }
      }
    };

    var strToNum = function(s) {
      var num = 0;
      for (var i = 0; i < s.length; i += 1) {
        num = num * 10 + chatToNum(s.charAt(i) );
      }
      return num;
    };

    var chatToNum = function(c) {
      if ('0' <= c && c <= '9') {
        return c.charCodeAt(0) - '0'.charCodeAt(0);
      }
      throw 'illegal char :' + c;
    };

    return _this;
  };

  //---------------------------------------------------------------------
  // qrAlphaNum
  //---------------------------------------------------------------------

  var qrAlphaNum = function(data) {

    var _mode = QRMode.MODE_ALPHA_NUM;
    var _data = data;

    var _this = {};

    _this.getMode = function() {
      return _mode;
    };

    _this.getLength = function(buffer) {
      return _data.length;
    };

    _this.write = function(buffer) {

      var s = _data;

      var i = 0;

      while (i + 1 < s.length) {
        buffer.put(
          getCode(s.charAt(i) ) * 45 +
          getCode(s.charAt(i + 1) ), 11);
        i += 2;
      }

      if (i < s.length) {
        buffer.put(getCode(s.charAt(i) ), 6);
      }
    };

    var getCode = function(c) {

      if ('0' <= c && c <= '9') {
        return c.charCodeAt(0) - '0'.charCodeAt(0);
      } else if ('A' <= c && c <= 'Z') {
        return c.charCodeAt(0) - 'A'.charCodeAt(0) + 10;
      } else {
        switch (c) {
        case ' ' : return 36;
        case '$' : return 37;
        case '%' : return 38;
        case '*' : return 39;
        case '+' : return 40;
        case '-' : return 41;
        case '.' : return 42;
        case '/' : return 43;
        case ':' : return 44;
        default :
          throw 'illegal char :' + c;
        }
      }
    };

    return _this;
  };

  //---------------------------------------------------------------------
  // qr8BitByte
  //---------------------------------------------------------------------

  var qr8BitByte = function(data) {

    var _mode = QRMode.MODE_8BIT_BYTE;
    var _data = data;
    var _bytes = qrcode.stringToBytes(data);

    var _this = {};

    _this.getMode = function() {
      return _mode;
    };

    _this.getLength = function(buffer) {
      return _bytes.length;
    };

    _this.write = function(buffer) {
      for (var i = 0; i < _bytes.length; i += 1) {
        buffer.put(_bytes[i], 8);
      }
    };

    return _this;
  };

  //---------------------------------------------------------------------
  // qrKanji
  //---------------------------------------------------------------------

  var qrKanji = function(data) {

    var _mode = QRMode.MODE_KANJI;
    var _data = data;

    var stringToBytes = qrcode.stringToBytesFuncs['SJIS'];
    if (!stringToBytes) {
      throw 'sjis not supported.';
    }
    !function(c, code) {
      // self test for sjis support.
      var test = stringToBytes(c);
      if (test.length != 2 || ( (test[0] << 8) | test[1]) != code) {
        throw 'sjis not supported.';
      }
    }('\u53cb', 0x9746);

    var _bytes = stringToBytes(data);

    var _this = {};

    _this.getMode = function() {
      return _mode;
    };

    _this.getLength = function(buffer) {
      return ~~(_bytes.length / 2);
    };

    _this.write = function(buffer) {

      var data = _bytes;

      var i = 0;

      while (i + 1 < data.length) {

        var c = ( (0xff & data[i]) << 8) | (0xff & data[i + 1]);

        if (0x8140 <= c && c <= 0x9FFC) {
          c -= 0x8140;
        } else if (0xE040 <= c && c <= 0xEBBF) {
          c -= 0xC140;
        } else {
          throw 'illegal char at ' + (i + 1) + '/' + c;
        }

        c = ( (c >>> 8) & 0xff) * 0xC0 + (c & 0xff);

        buffer.put(c, 13);

        i += 2;
      }

      if (i < data.length) {
        throw 'illegal char at ' + (i + 1);
      }
    };

    return _this;
  };

  //=====================================================================
  // GIF Support etc.
  //

  //---------------------------------------------------------------------
  // byteArrayOutputStream
  //---------------------------------------------------------------------

  var byteArrayOutputStream = function() {

    var _bytes = [];

    var _this = {};

    _this.writeByte = function(b) {
      _bytes.push(b & 0xff);
    };

    _this.writeShort = function(i) {
      _this.writeByte(i);
      _this.writeByte(i >>> 8);
    };

    _this.writeBytes = function(b, off, len) {
      off = off || 0;
      len = len || b.length;
      for (var i = 0; i < len; i += 1) {
        _this.writeByte(b[i + off]);
      }
    };

    _this.writeString = function(s) {
      for (var i = 0; i < s.length; i += 1) {
        _this.writeByte(s.charCodeAt(i) );
      }
    };

    _this.toByteArray = function() {
      return _bytes;
    };

    _this.toString = function() {
      var s = '';
      s += '[';
      for (var i = 0; i < _bytes.length; i += 1) {
        if (i > 0) {
          s += ',';
        }
        s += _bytes[i];
      }
      s += ']';
      return s;
    };

    return _this;
  };

  //---------------------------------------------------------------------
  // base64EncodeOutputStream
  //---------------------------------------------------------------------

  var base64EncodeOutputStream = function() {

    var _buffer = 0;
    var _buflen = 0;
    var _length = 0;
    var _base64 = '';

    var _this = {};

    var writeEncoded = function(b) {
      _base64 += String.fromCharCode(encode(b & 0x3f) );
    };

    var encode = function(n) {
      if (n < 0) {
        // error.
      } else if (n < 26) {
        return 0x41 + n;
      } else if (n < 52) {
        return 0x61 + (n - 26);
      } else if (n < 62) {
        return 0x30 + (n - 52);
      } else if (n == 62) {
        return 0x2b;
      } else if (n == 63) {
        return 0x2f;
      }
      throw 'n:' + n;
    };

    _this.writeByte = function(n) {

      _buffer = (_buffer << 8) | (n & 0xff);
      _buflen += 8;
      _length += 1;

      while (_buflen >= 6) {
        writeEncoded(_buffer >>> (_buflen - 6) );
        _buflen -= 6;
      }
    };

    _this.flush = function() {

      if (_buflen > 0) {
        writeEncoded(_buffer << (6 - _buflen) );
        _buffer = 0;
        _buflen = 0;
      }

      if (_length % 3 != 0) {
        // padding
        var padlen = 3 - _length % 3;
        for (var i = 0; i < padlen; i += 1) {
          _base64 += '=';
        }
      }
    };

    _this.toString = function() {
      return _base64;
    };

    return _this;
  };

  //---------------------------------------------------------------------
  // base64DecodeInputStream
  //---------------------------------------------------------------------

  var base64DecodeInputStream = function(str) {

    var _str = str;
    var _pos = 0;
    var _buffer = 0;
    var _buflen = 0;

    var _this = {};

    _this.read = function() {

      while (_buflen < 8) {

        if (_pos >= _str.length) {
          if (_buflen == 0) {
            return -1;
          }
          throw 'unexpected end of file./' + _buflen;
        }

        var c = _str.charAt(_pos);
        _pos += 1;

        if (c == '=') {
          _buflen = 0;
          return -1;
        } else if (c.match(/^\s$/) ) {
          // ignore if whitespace.
          continue;
        }

        _buffer = (_buffer << 6) | decode(c.charCodeAt(0) );
        _buflen += 6;
      }

      var n = (_buffer >>> (_buflen - 8) ) & 0xff;
      _buflen -= 8;
      return n;
    };

    var decode = function(c) {
      if (0x41 <= c && c <= 0x5a) {
        return c - 0x41;
      } else if (0x61 <= c && c <= 0x7a) {
        return c - 0x61 + 26;
      } else if (0x30 <= c && c <= 0x39) {
        return c - 0x30 + 52;
      } else if (c == 0x2b) {
        return 62;
      } else if (c == 0x2f) {
        return 63;
      } else {
        throw 'c:' + c;
      }
    };

    return _this;
  };

  //---------------------------------------------------------------------
  // gifImage (B/W)
  //---------------------------------------------------------------------

  var gifImage = function(width, height) {

    var _width = width;
    var _height = height;
    var _data = new Array(width * height);

    var _this = {};

    _this.setPixel = function(x, y, pixel) {
      _data[y * _width + x] = pixel;
    };

    _this.write = function(out) {

      //---------------------------------
      // GIF Signature

      out.writeString('GIF87a');

      //---------------------------------
      // Screen Descriptor

      out.writeShort(_width);
      out.writeShort(_height);

      out.writeByte(0x80); // 2bit
      out.writeByte(0);
      out.writeByte(0);

      //---------------------------------
      // Global Color Map

      // black
      out.writeByte(0x00);
      out.writeByte(0x00);
      out.writeByte(0x00);

      // white
      out.writeByte(0xff);
      out.writeByte(0xff);
      out.writeByte(0xff);

      //---------------------------------
      // Image Descriptor

      out.writeString(',');
      out.writeShort(0);
      out.writeShort(0);
      out.writeShort(_width);
      out.writeShort(_height);
      out.writeByte(0);

      //---------------------------------
      // Local Color Map

      //---------------------------------
      // Raster Data

      var lzwMinCodeSize = 2;
      var raster = getLZWRaster(lzwMinCodeSize);

      out.writeByte(lzwMinCodeSize);

      var offset = 0;

      while (raster.length - offset > 255) {
        out.writeByte(255);
        out.writeBytes(raster, offset, 255);
        offset += 255;
      }

      out.writeByte(raster.length - offset);
      out.writeBytes(raster, offset, raster.length - offset);
      out.writeByte(0x00);

      //---------------------------------
      // GIF Terminator
      out.writeString(';');
    };

    var bitOutputStream = function(out) {

      var _out = out;
      var _bitLength = 0;
      var _bitBuffer = 0;

      var _this = {};

      _this.write = function(data, length) {

        if ( (data >>> length) != 0) {
          throw 'length over';
        }

        while (_bitLength + length >= 8) {
          _out.writeByte(0xff & ( (data << _bitLength) | _bitBuffer) );
          length -= (8 - _bitLength);
          data >>>= (8 - _bitLength);
          _bitBuffer = 0;
          _bitLength = 0;
        }

        _bitBuffer = (data << _bitLength) | _bitBuffer;
        _bitLength = _bitLength + length;
      };

      _this.flush = function() {
        if (_bitLength > 0) {
          _out.writeByte(_bitBuffer);
        }
      };

      return _this;
    };

    var getLZWRaster = function(lzwMinCodeSize) {

      var clearCode = 1 << lzwMinCodeSize;
      var endCode = (1 << lzwMinCodeSize) + 1;
      var bitLength = lzwMinCodeSize + 1;

      // Setup LZWTable
      var table = lzwTable();

      for (var i = 0; i < clearCode; i += 1) {
        table.add(String.fromCharCode(i) );
      }
      table.add(String.fromCharCode(clearCode) );
      table.add(String.fromCharCode(endCode) );

      var byteOut = byteArrayOutputStream();
      var bitOut = bitOutputStream(byteOut);

      // clear code
      bitOut.write(clearCode, bitLength);

      var dataIndex = 0;

      var s = String.fromCharCode(_data[dataIndex]);
      dataIndex += 1;

      while (dataIndex < _data.length) {

        var c = String.fromCharCode(_data[dataIndex]);
        dataIndex += 1;

        if (table.contains(s + c) ) {

          s = s + c;

        } else {

          bitOut.write(table.indexOf(s), bitLength);

          if (table.size() < 0xfff) {

            if (table.size() == (1 << bitLength) ) {
              bitLength += 1;
            }

            table.add(s + c);
          }

          s = c;
        }
      }

      bitOut.write(table.indexOf(s), bitLength);

      // end code
      bitOut.write(endCode, bitLength);

      bitOut.flush();

      return byteOut.toByteArray();
    };

    var lzwTable = function() {

      var _map = {};
      var _size = 0;

      var _this = {};

      _this.add = function(key) {
        if (_this.contains(key) ) {
          throw 'dup key:' + key;
        }
        _map[key] = _size;
        _size += 1;
      };

      _this.size = function() {
        return _size;
      };

      _this.indexOf = function(key) {
        return _map[key];
      };

      _this.contains = function(key) {
        return typeof _map[key] != 'undefined';
      };

      return _this;
    };

    return _this;
  };

  var createDataURL = function(width, height, getPixel) {
    var gif = gifImage(width, height);
    for (var y = 0; y < height; y += 1) {
      for (var x = 0; x < width; x += 1) {
        gif.setPixel(x, y, getPixel(x, y) );
      }
    }

    var b = byteArrayOutputStream();
    gif.write(b);

    var base64 = base64EncodeOutputStream();
    var bytes = b.toByteArray();
    for (var i = 0; i < bytes.length; i += 1) {
      base64.writeByte(bytes[i]);
    }
    base64.flush();

    return 'data:image/gif;base64,' + base64;
  };

  //---------------------------------------------------------------------
  // returns qrcode function.

  return qrcode;
}();

// multibyte support
!function() {

  qrcode.stringToBytesFuncs['UTF-8'] = function(s) {
    // http://stackoverflow.com/questions/18729405/how-to-convert-utf8-string-to-byte-array
    function toUTF8Array(str) {
      var utf8 = [];
      for (var i=0; i < str.length; i++) {
        var charcode = str.charCodeAt(i);
        if (charcode < 0x80) utf8.push(charcode);
        else if (charcode < 0x800) {
          utf8.push(0xc0 | (charcode >> 6),
              0x80 | (charcode & 0x3f));
        }
        else if (charcode < 0xd800 || charcode >= 0xe000) {
          utf8.push(0xe0 | (charcode >> 12),
              0x80 | ((charcode>>6) & 0x3f),
              0x80 | (charcode & 0x3f));
        }
        // surrogate pair
        else {
          i++;
          // UTF-16 encodes 0x10000-0x10FFFF by
          // subtracting 0x10000 and splitting the
          // 20 bits of 0x0-0xFFFFF into two halves
          charcode = 0x10000 + (((charcode & 0x3ff)<<10)
            | (str.charCodeAt(i) & 0x3ff));
          utf8.push(0xf0 | (charcode >>18),
              0x80 | ((charcode>>12) & 0x3f),
              0x80 | ((charcode>>6) & 0x3f),
              0x80 | (charcode & 0x3f));
        }
      }
      return utf8;
    }
    return toUTF8Array(s);
  };

}();

(function (factory) {
  if (typeof define === 'function' && define.amd) {
      define([], factory);
  } else if (typeof exports === 'object') {
      module.exports = factory();
  }
}(function () {
    return qrcode;
}));

  const ROOT_ID = "jellyfin-subscriptions-enhancer-root";
  const STYLE_ID = "jellyfin-subscriptions-enhancer-style";
  const TARGET_LIBRARY = "Library";
  const SCOPE_LIBRARY = "Library";
  const TARGET_ACTOR = "Actor";
  const TARGET_TAG = "Tag";
  const SCOPE_ALL = "AllAuthorizedLibraries";
  const DELIVERY_PAGE_SIZE = 20;
  // qrcode-generator is injected by scripts/build.mjs before the ordered modules.
  // @ts-ignore
  const qrCodeFactory = qrcode;
  /** @type {any} */
  const state = {
    mounted: false,
    mounting: false,
    userId: null,
    open: false,
    busy: false,
    subscriptions: [],
    deliveries: [],
    deliveryView: "main",
    deliveryPage: 0,
    deliveryPageRows: [],
    deliveryPageHasNext: false,
    deliveryPageLoading: false,
    channels: [],
    providers: [],
    libraries: [],
    context: null,
    channelEditor: null,
    channelSetup: null,
    channelSetupTimer: null,
    subscriptionEditor: null,
    confirmDeleteChannelId: null,
    subscriptionCategory: "actor",
    subscriptionFilter: "",
    nativeMenuContext: null,
  };

  /** @returns {any} */
  function getApiClient() {
    return /** @type {any} */ (window).ApiClient ?? null;
  }

  /** @param {unknown} value */
  function normalizeId(value) {
    const text = String(value ?? "").trim().toLowerCase();
    return /^[0-9a-f-]{32,36}$/.test(text) ? text.replaceAll("-", "") : text;
  }

  /**
   * Jellyfin's server JSON serializer currently emits PascalCase while some
   * installations and test doubles use camelCase. Accept both without tying
   * the enhancer to a global serializer setting.
   * @param {any} value
   * @param {string} name
   * @returns {any}
   */
  function property(value, name) {
    if (!value) {
      return undefined;
    }

    const pascalName = `${name.charAt(0).toUpperCase()}${name.slice(1)}`;
    return value[name] ?? value[pascalName];
  }

  function currentUserId() {
    const client = getApiClient();
    return typeof client?.getCurrentUserId === "function" ? client.getCurrentUserId() : null;
  }

  /**
   * @param {string} path
   * @param {string} [method]
   * @param {any} [body]
   * @param {boolean} [expectsJson]
   * @returns {Promise<any>}
   */
  async function request(path, method = "GET", body = undefined, expectsJson = true) {
    const client = getApiClient();
    if (!client || typeof client.getUrl !== "function" || typeof client.ajax !== "function") {
      throw new Error("api_client_unavailable");
    }

    /** @type {any} */
    const options = {
      type: method,
      url: client.getUrl(path),
    };
    if (expectsJson) {
      options.dataType = "json";
    }
    if (body !== undefined) {
      options.contentType = "application/json";
      options.data = JSON.stringify(body);
    }

    return client.ajax(options);
  }

  function getHashParameters() {
    const questionMark = location.hash.indexOf("?");
    return new URLSearchParams(questionMark >= 0 ? location.hash.slice(questionMark + 1) : "");
  }

  /**
   * @param {URLSearchParams} parameters
   * @param {string} name
   */
  function getParameterIgnoreCase(parameters, name) {
    const wanted = name.toLowerCase();
    for (const [key, value] of parameters.entries()) {
      if (key.toLowerCase() === wanted) {
        return value;
      }
    }

    return null;
  }

  /** @param {string} itemId */
  async function getItem(itemId) {
    const userId = currentUserId();
    if (!userId || !itemId) {
      return null;
    }

    const client = getApiClient();
    return typeof client?.getItem === "function"
      ? client.getItem(userId, itemId)
      : request(`Users/${encodeURIComponent(userId)}/Items/${encodeURIComponent(itemId)}`);
  }

  /** @param {string} itemId */
  async function resolveItemLibrary(itemId) {
    const userId = currentUserId();
    if (!userId || !itemId) {
      return null;
    }

    try {
      const ancestors = await request(
        `Items/${encodeURIComponent(itemId)}/Ancestors?userId=${encodeURIComponent(userId)}`,
      );
      const library = Array.isArray(ancestors)
        ? ancestors.find((/** @type {any} */ item) => property(item, "type") === "CollectionFolder")
        : null;
      return library
        ? { id: property(library, "id"), name: property(library, "name") || "当前媒体库" }
        : null;
    } catch {
      return null;
    }
  }

  async function resolvePageContext() {
    const userId = currentUserId();
    if (!userId) {
      return null;
    }

    const parameters = getHashParameters();
    const explicitTag = getParameterIgnoreCase(parameters, "tag");
    if (explicitTag) {
      const libraryId = getParameterIgnoreCase(parameters, "topParentId");
      const library = libraryId ? await getItem(libraryId).catch(() => null) : null;
      return {
        kind: "tag",
        id: explicitTag.trim().toUpperCase(),
        name: explicitTag.trim(),
        libraryId: property(library, "id") || null,
        libraryName: property(library, "name") || null,
      };
    }

    const itemId = getParameterIgnoreCase(parameters, "id");
    if (itemId) {
      try {
        const item = await getItem(itemId);
        if (!item) {
          return null;
        }

        if (property(item, "type") === "Person") {
          const libraryId = getParameterIgnoreCase(parameters, "topParentId");
          const library = libraryId ? await getItem(libraryId).catch(() => null) : null;
          return {
            kind: "actor",
            id: property(item, "id"),
            name: property(item, "name") || "演员",
            libraryId: property(library, "id") || null,
            libraryName: property(library, "name") || null,
          };
        }

        const people = Array.isArray(property(item, "people"))
          ? property(item, "people")
              .filter((/** @type {any} */ person) => property(person, "type") === "Actor" && property(person, "id"))
              .map((/** @type {any} */ person) => ({ id: property(person, "id"), name: property(person, "name") || "演员" }))
          : [];
        const tags = Array.isArray(property(item, "tags"))
          ? property(item, "tags")
              .map((/** @type {any} */ tag) => String(tag || "").trim())
              .filter(Boolean)
              .map((/** @type {string} */ tag) => ({ id: tag.toUpperCase(), name: tag }))
          : [];
        const library = await resolveItemLibrary(property(item, "id"));
        return {
          kind: "item",
          id: property(item, "id"),
          name: property(item, "name") || "当前媒体",
          people,
          tags,
          libraryId: library?.id || null,
          libraryName: library?.name || null,
        };
      } catch {
        return null;
      }
    }

    const libraryId = getParameterIgnoreCase(parameters, "topParentId");
    if (!libraryId) {
      return null;
    }

    try {
      const item = await getItem(libraryId);
      if (!item || property(item, "type") !== "CollectionFolder") {
        return null;
      }

      return { kind: "library", id: property(item, "id"), name: property(item, "name") || "当前媒体库" };
    } catch {
      return null;
    }
  }

  async function loadLibraries() {
    const userId = currentUserId();
    if (!userId) {
      return [];
    }

    try {
      const response = await request(`Users/${encodeURIComponent(userId)}/Views`);
      const items = property(response, "items");
      return Array.isArray(items)
        ? items
            .filter((item) => property(item, "type") === "CollectionFolder")
            .map((item) => ({ id: property(item, "id"), name: property(item, "name") || "媒体库" }))
        : [];
    } catch {
      return [];
    }
  }

  function installStyles() {
    if (document.getElementById(STYLE_ID)) {
      return;
    }

    const style = document.createElement("style");
    style.id = STYLE_ID;
    style.textContent = `
      #${ROOT_ID} { position: fixed; inset: 0; z-index: 12000; pointer-events: none; font-family: inherit; }
      #${ROOT_ID} * { box-sizing: border-box; }
      .jfs-backdrop { pointer-events: auto; position: absolute; inset: 0; background: rgba(0,0,0,.55); display: flex; justify-content: flex-end; }
      .jfs-panel { width: min(440px, 100vw); height: 100%; overflow: auto; background: #181818; color: #fff; padding: 24px; box-shadow: -12px 0 36px rgba(0,0,0,.45); }
      .jfs-header { display: flex; align-items: center; justify-content: space-between; gap: 16px; margin-bottom: 20px; }
      .jfs-title { margin: 0; font-size: 1.7rem; }
      .jfs-close { border: 0; border-radius: 50%; width: 40px; height: 40px; background: #333; color: #fff; cursor: pointer; font-size: 1.3rem; }
      .jfs-card { border: 1px solid #3a3a3a; border-radius: 12px; padding: 16px; margin: 0 0 14px; background: #222; }
      .jfs-card-title { margin: 0 0 8px; font-size: 1.05rem; }
      .jfs-muted { color: #bbb; line-height: 1.45; }
      .jfs-row { display: flex; align-items: center; justify-content: space-between; gap: 12px; }
      .jfs-button { border: 0; border-radius: 8px; padding: 10px 14px; background: #00a4dc; color: #fff; font: inherit; font-weight: 700; cursor: pointer; }
      .jfs-button[disabled] { opacity: .55; cursor: wait; }
      .jfs-button-secondary { background: #444; }
      .jfs-button-danger { background: #9f2f2f; }
      .jfs-list { display: grid; gap: 10px; margin-top: 12px; }
      .jfs-item { border-top: 1px solid #3a3a3a; padding-top: 12px; }
      .jfs-inline-editor { margin-top: 14px; border: 1px solid #46545a; border-radius: 10px; padding: 14px; background: #1b1f21; }
      .jfs-actions { display: flex; flex-wrap: wrap; gap: 8px; margin-top: 12px; }
      .jfs-form { display: grid; gap: 14px; margin-top: 14px; }
      .jfs-field { display: grid; gap: 6px; }
      .jfs-field-label { color: #ddd; font-size: .92rem; font-weight: 700; }
      .jfs-input, .jfs-select { width: 100%; min-height: 42px; border: 1px solid #555; border-radius: 7px; padding: 9px 11px; background: #111; color: #fff; font: inherit; }
      .jfs-check { display: flex; align-items: center; gap: 9px; color: #ddd; }
      .jfs-check input { width: 18px; height: 18px; }
      .jfs-badge { display: inline-block; border-radius: 999px; padding: 3px 8px; margin: 4px 5px 0 0; background: #3a3a3a; color: #ddd; font-size: .8rem; }
      .jfs-badge-recommended { background: #075b45; color: #d6fff1; }
      .jfs-callout { border-left: 3px solid #00a4dc; padding: 10px 12px; margin: 10px 0; background: #1a3038; color: #ddd; line-height: 1.45; }
      .jfs-notification-preview { border: 1px solid #46545a; border-radius: 10px; padding: 12px 14px; margin: 0; background: linear-gradient(145deg, #202a2e, #192125); color: #f4f4f4; }
      .jfs-preview-label { margin-bottom: 9px; color: #9fcfe0; font-size: .78rem; font-weight: 700; letter-spacing: .02em; }
      .jfs-preview-title { display: block; margin-bottom: 5px; font-size: .98rem; }
      .jfs-preview-body { color: #f1f1f1; line-height: 1.45; }
      .jfs-preview-note { margin-top: 9px; padding-top: 9px; border-top: 1px solid #3b484d; color: #b9c4c8; font-size: .82rem; line-height: 1.45; }
      .jfs-download-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(240px, 100%), 1fr)); gap: 12px; margin: 10px 0; }
      .jfs-download-card { min-width: 0; border: 1px solid #46545a; border-radius: 10px; padding: 12px; background: #192125; }
      .jfs-download-card .jfs-subheading { margin-top: 0; text-align: center; }
      .jfs-download-card .jfs-qr { width: min(220px, 100%); }
      .jfs-download-card .jfs-actions { justify-content: center; }
      .jfs-qr { display: block; width: min(280px, 100%); aspect-ratio: 1; margin: 14px auto; border: 8px solid #fff; border-radius: 10px; background: #fff; }
      .jfs-qr-status { text-align: center; }
      .jfs-secret-value { display: block; overflow-wrap: anywhere; margin: 6px 0 12px; border-radius: 6px; padding: 10px; background: #111; color: #d8f5ff; user-select: all; }
      .jfs-subheading { margin: 16px 0 6px; font-size: 1rem; }
      .jfs-channel-editor-heading { scroll-margin-top: 16px; }
      .jfs-subscription-editor-heading { scroll-margin-top: 16px; }
      .jfs-channel-editor-heading:focus-visible, .jfs-subscription-editor-heading:focus-visible { border-radius: 4px; outline: 2px solid #00a4dc; outline-offset: 4px; }
      .jfs-targets { display: flex; flex-wrap: wrap; gap: 8px; margin-top: 10px; }
      .jfs-target-button { border: 1px solid #555; border-radius: 999px; padding: 7px 11px; background: #303030; color: #fff; font: inherit; cursor: pointer; }
      .jfs-target-button[data-active="true"] { border-color: #00a4dc; background: #064d66; }
      .jfs-menu-entry { margin-left: 4px; min-width: 40px; height: 40px; border: 0; border-radius: 50%; background: transparent; color: inherit; font: inherit; cursor: pointer; }
      .jfs-toast { pointer-events: none; position: absolute; left: 50%; bottom: 88px; transform: translateX(-50%); border-radius: 8px; padding: 12px 18px; color: #fff; background: #222; box-shadow: 0 6px 24px rgba(0,0,0,.45); }
      @media (max-width: 520px) { .jfs-panel { padding: 18px; } }
    `;
    document.head.append(style);
  }

  /**
   * @param {string} tagName
   * @param {string | null} className
   * @param {string | null} [text]
   * @returns {any}
   */
  function element(tagName, className, text = null) {
    /** @type {any} */
    const node = document.createElement(tagName);
    if (className) {
      node.className = className;
    }

    if (text !== null) {
      node.textContent = text;
    }

    return node;
  }

  /** @param {string} payload @param {string} alt */
  function createLocalQrImage(payload, alt) {
    const code = qrCodeFactory(0, "M");
    code.addData(payload);
    code.make();
    const image = element("img", "jfs-qr");
    image.src = code.createDataURL(5, 8);
    image.alt = alt;
    return image;
  }

  /** @param {string} message */
  function showToast(message) {
    const root = document.getElementById(ROOT_ID);
    if (!root) {
      return;
    }

    root.querySelector(".jfs-toast")?.remove();
    const toast = element("div", "jfs-toast", message);
    toast.setAttribute("role", "status");
    toast.setAttribute("aria-live", "polite");
    root.append(toast);
    window.setTimeout(() => toast.remove(), 2600);
  }

  /** @param {unknown} value */
  function booleanValue(value) {
    return value === true || value === 1 || String(value).toLowerCase() === "true";
  }

  /** @param {unknown} value */
  function privacyLabel(value) {
    const numeric = privacyValue(value);
    if (numeric === 0) {
      return "标准通知";
    }

    return "隐私通知";
  }

  /** @param {unknown} value */
  function privacyValue(value) {
    const text = String(value ?? "").toLowerCase();
    if (value === 0 || text === "0" || text === "full") {
      return 0;
    }

    return 1;
  }

  /** @param {unknown} value */
  function notificationSourceName(value) {
    const normalized = String(value ?? "").trim().replace(/\s+/g, " ");
    return normalized || "Jellyfin";
  }

  /** @param {unknown} value @param {unknown} sourceName */
  function privacyPreviewModel(value, sourceName) {
    const title = `${notificationSourceName(sourceName)} 演员订阅`;
    if (privacyValue(value) === 0) {
      return {
        title,
        body: "示例演员上架了《示例影片》",
        note: "会显示订阅对象、媒体标题和 Jellyfin 详情链接。标签或媒体库命中时还会附带演员。",
      };
    }

    return {
      title,
      body: "你订阅的演员有新内容上架",
      note: "不会显示订阅名称、媒体标题、演员、图片或链接。",
    };
  }

  /**
   * @param {HTMLElement} container
   * @param {unknown} value
   * @param {unknown} sourceName
   */
  function renderPrivacyPreview(container, value, sourceName) {
    const preview = privacyPreviewModel(value, sourceName);
    container.replaceChildren(
      element("div", "jfs-preview-label", "效果预览 · 演员订阅命中示例"),
      element("strong", "jfs-preview-title", preview.title),
      element("div", "jfs-preview-body", preview.body),
      element("div", "jfs-preview-note", preview.note),
    );
  }

  /** @param {unknown} value */
  function healthLabel(value) {
    const status = String(value || "unknown").toLowerCase();
    if (status === "healthy") {
      return "渠道正常";
    }

    if (status === "error") {
      return "渠道异常";
    }

    if (status === "disabled") {
      return "已停用";
    }

    return "尚未验证";
  }

  /** @param {unknown} value */
  function deliveryStatusLabel(value) {
    const numeric = Number(value);
    const normalized = String(value || "").toLowerCase();
    if (numeric === 0 || normalized === "pending") return "等待投递";
    if (numeric === 1 || normalized === "sending") return "正在投递";
    if (numeric === 2 || normalized === "sent") return "已发送";
    if (numeric === 3 || normalized === "retry") return "等待重试";
    if (numeric === 4 || normalized === "failed") return "投递失败";
    if (numeric === 5 || normalized === "skipped") return "已跳过";
    return "未知状态";
  }

  /** @param {unknown} code */
  function deliveryErrorLabel(code) {
    const value = String(code || "");
    /** @type {Record<string, string>} */
    const messages = {
      access_denied: "发送前权限复核未通过",
      media_unavailable: "媒体已不存在或元数据不可用",
      channel_unavailable: "通知渠道已停用或删除",
      provider_unavailable: "通知渠道类型当前不可用",
      subscriptions_no_longer_match: "订阅规则已变化，不再匹配",
      invalid_channel_configuration: "通知渠道配置无法读取",
      invalid_delivery_item: "投递记录缺少有效媒体信息",
      user_not_allowed: "管理员已停用此用户的订阅权限",
      dispatch_lease_expired: "上次投递被中断，系统已自动恢复",
      dispatch_unexpected_error: "投递发生临时内部错误",
    };
    return messages[value] || (value ? safeProviderError({ detail: value }) : "");
  }

  /** @param {unknown} value */
  function formatDateTime(value) {
    if (!value) {
      return null;
    }

    const date = new Date(String(value));
    return Number.isNaN(date.getTime()) ? null : date.toLocaleString();
  }

  /** @param {unknown} error */
  function safeErrorCode(error) {
    let code = property(error, "detail") || property(property(error, "responseJSON"), "detail");
    if (!code && typeof property(error, "responseText") === "string") {
      try {
        code = property(JSON.parse(property(error, "responseText")), "detail");
      } catch {
        code = null;
      }
    }

    return String(code || "");
  }

  /** @param {unknown} error */
  function safeProviderError(error) {
    const value = safeErrorCode(error);
    if (value.includes("timeout") || value.includes("transport") || value.includes("dns")) {
      return "连接目标服务失败，请稍后重试";
    }

    if (value.includes("http_429")) {
      return "目标服务请求过于频繁，请稍后重试";
    }

    if (value === "invalid_serverchan_sendkey" || value === "serverchan_code_40001") {
      return "Server酱 SendKey 无效或已失效";
    }

    if (value === "invalid_pushplus_token" || value === "pushplus_code_903") {
      return "PushPlus Token 无效或已失效";
    }

    if (value.startsWith("serverchan_code_")) {
      return `Server酱拒绝请求（${value}）`;
    }

    if (value.startsWith("pushplus_code_")) {
      return `PushPlus拒绝请求（${value}）`;
    }

    if (value.startsWith("feishu_code_")) {
      return `飞书拒绝请求（${value}）`;
    }

    if (value === "wxpusher_admin_not_configured") {
      return "管理员尚未配置 WxPusher 应用，或应用凭据已被移除";
    }

    if (value === "invalid_wxpusher_uid" || value === "wxpusher_scan_invalid_uid") {
      return "WxPusher 用户绑定无效，请删除渠道后重新扫码";
    }

    if (value.startsWith("wxpusher_recipient_code_")) {
      return `WxPusher 未能投递给当前用户（${value}），请重新扫码绑定`;
    }

    if (value.startsWith("wxpusher_")) {
      return `WxPusher 请求失败（${value}）`;
    }

    if (value === "ntfy_admin_not_configured") {
      return "管理员尚未配置 ntfy 服务器和发布 Token";
    }

    if (value === "ntfy_server_changed_reprovision_required") {
      return "管理员已更换 ntfy 服务器，请删除此渠道后重新开通";
    }

    if (value === "invalid_ntfy_channel") {
      return "ntfy Topic 配置无效，请删除此渠道后重新开通";
    }

    if (value === "ntfy_http_401" || value === "ntfy_http_403") {
      return "ntfy 发布 Token 无效或没有 jfs-* 写入权限";
    }

    if (value.startsWith("ntfy_")) {
      return `ntfy 请求失败（${value}）`;
    }

    return "测试失败，请检查凭据、额度和目标服务状态";
  }

  /** @param {unknown} error */
  function safeSubscriptionError(error) {
    const value = safeErrorCode(error);
    /** @type {Record<string, string>} */
    const messages = {
      actor_not_accessible_in_scope: "该演员在所选媒体库中没有可访问媒体；请选择演员实际所在的媒体库，或改为全部授权媒体库",
      tag_not_accessible_in_scope: "所选媒体库中没有可访问的同名标签；请选择正确媒体库或全部授权媒体库",
      scope_library_not_accessible: "当前账号无权访问所选媒体库",
      library_not_accessible: "当前账号无权订阅该媒体库",
      library_scope_mismatch: "订阅目标与所选媒体库不一致",
      item_not_accessible: "当前账号已无法访问对应媒体",
      user_not_found: "无法确认当前 Jellyfin 用户身份",
      media_access_adapter_pending: "当前 Jellyfin 版本的权限适配尚未就绪",
    };
    return messages[value] || "操作失败，请检查媒体库范围和通知渠道权限";
  }

  /** @param {unknown} value */
  function providerLabel(value) {
    const key = String(value).toLowerCase();
    const descriptor = state.providers.find(
      (/** @type {any} */ provider) => String(property(provider, "key")).toLowerCase() === key,
    );
    return property(descriptor, "displayName") || key || "通知渠道";
  }

  function availableProviders() {
    return state.providers.filter(
      (/** @type {any} */ provider) => booleanValue(property(provider, "available")),
    );
  }

  function visibleProviders() {
    return state.providers.filter((/** @type {any} */ provider) => {
      if (!booleanValue(property(provider, "implemented"))) {
        return false;
      }

      return String(property(provider, "availabilityReason") || "") !== "provider_not_allowed";
    });
  }

  /** @param {string} providerKey */
  function providerFields(providerKey) {
    const descriptor = state.providers.find(
      (/** @type {any} */ provider) => normalizeId(property(provider, "key")) === normalizeId(providerKey),
    );
    const fields = property(descriptor, "configurationFields");
    return Array.isArray(fields) ? fields : [];
  }

  /** @param {string} providerKey */
  function providerSetupKind(providerKey) {
    const descriptor = state.providers.find(
      (/** @type {any} */ provider) => normalizeId(property(provider, "key")) === normalizeId(providerKey),
    );
    return String(property(descriptor, "setupKind") || "form").toLowerCase();
  }

  /**
   * @param {any} subscription
   * @param {string} libraryId
   */

  /** @param {any} subscription @param {string} libraryId */
  function isLibrarySubscription(subscription, libraryId) {
    const targetType = property(subscription, "targetType");
    const scopeType = property(subscription, "scopeType");
    return (targetType === TARGET_LIBRARY || targetType === 1)
      && normalizeId(property(subscription, "targetId")) === normalizeId(libraryId)
      && (scopeType === SCOPE_LIBRARY || scopeType === 0)
      && normalizeId(property(subscription, "scopeLibraryId")) === normalizeId(libraryId);
  }

  async function refreshState() {
    if (state.busy) {
      return;
    }

    state.busy = true;
    render();
    try {
      const status = await request("Subscriptions/Status");
      if (!property(status, "enabled") || !property(status, "writeApiReady") || !property(status, "webEnhancerReady")) {
        throw new Error("backend_not_ready");
      }

      state.providers = Array.isArray(property(status, "providers")) ? property(status, "providers") : [];

      const [subscriptions, deliveries, channels, context, libraries] = await Promise.all([
        request("Subscriptions"),
        request("Subscriptions/Deliveries?limit=5"),
        request("Subscriptions/Channels"),
        resolvePageContext(),
        loadLibraries(),
      ]);
      state.subscriptions = Array.isArray(subscriptions) ? subscriptions : [];
      state.deliveries = Array.isArray(deliveries) ? deliveries : [];
      state.channels = Array.isArray(channels) ? channels : [];
      state.context = context;
      state.libraries = libraries;
    } catch {
      showToast("订阅服务暂不可用");
    } finally {
      state.busy = false;
      render();
    }
  }

  /** @param {number} page */
  async function loadDeliveryPage(page) {
    if (state.deliveryPageLoading) {
      return;
    }

    const targetPage = Math.max(0, Number(page) || 0);
    state.deliveryPageLoading = true;
    state.deliveryPage = targetPage;
    render();
    try {
      const offset = targetPage * DELIVERY_PAGE_SIZE;
      const rows = await request(
        `Subscriptions/Deliveries?limit=${DELIVERY_PAGE_SIZE + 1}&offset=${offset}`,
      );
      const values = Array.isArray(rows) ? rows : [];
      state.deliveryPageRows = values.slice(0, DELIVERY_PAGE_SIZE);
      state.deliveryPageHasNext = values.length > DELIVERY_PAGE_SIZE;
    } catch {
      state.deliveryPageRows = [];
      state.deliveryPageHasNext = false;
      showToast("无法加载全部投递记录");
    } finally {
      state.deliveryPageLoading = false;
      render();
    }
  }

  async function openDeliveryHistory() {
    state.deliveryView = "all";
    state.deliveryPageRows = [];
    state.deliveryPageHasNext = false;
    render();
    await loadDeliveryPage(0);
  }

  async function toggleCurrentLibrary() {
    const context = state.context;
    if (!context || state.busy) {
      return;
    }

    await toggleLibrary(context.id, context.name);
  }

  /** @param {string} libraryId @param {string} libraryName */
  async function toggleLibrary(libraryId, libraryName) {
    if (state.busy) {
      return;
    }

    const existing = state.subscriptions.find((/** @type {any} */ item) => isLibrarySubscription(item, libraryId));
    state.busy = true;
    render();
    try {
      if (existing) {
        await request(`Subscriptions/${encodeURIComponent(property(existing, "id"))}`, "DELETE", undefined, false);
        showToast("已取消订阅");
      } else {
        await request("Subscriptions", "POST", {
          targetType: 1,
          targetId: libraryId,
          targetName: libraryName,
          scopeType: 0,
          scopeLibraryId: libraryId,
        });
        showToast("已订阅当前媒体库");
      }
    } catch (error) {
      showToast(safeSubscriptionError(error));
    } finally {
      state.busy = false;
      await refreshState();
    }
  }

  /** @param {any} subscription @param {number} targetType @param {string} targetId @param {string | null} [scopeLibraryId] */
  function isTargetSubscription(subscription, targetType, targetId, scopeLibraryId = null) {
    const value = property(subscription, "targetType");
    const targetMatches = (value === targetType
      || (targetType === 0 && value === TARGET_ACTOR)
      || (targetType === 2 && value === TARGET_TAG))
      && normalizeId(property(subscription, "targetId")) === normalizeId(targetId);
    const scopeType = property(subscription, "scopeType");
    return targetMatches && (scopeLibraryId
      ? (scopeType === 0 || scopeType === SCOPE_LIBRARY)
        && normalizeId(property(subscription, "scopeLibraryId")) === normalizeId(scopeLibraryId)
      : scopeType === 1 || scopeType === SCOPE_ALL);
  }

  /** @param {number} targetType @param {string} targetId @param {string} targetName @param {string | null} [scopeLibraryId] */
  async function toggleTarget(targetType, targetId, targetName, scopeLibraryId = null) {
    if (state.busy) {
      return;
    }

    const existing = state.subscriptions.find(
      (/** @type {any} */ subscription) => isTargetSubscription(subscription, targetType, targetId, scopeLibraryId),
    );
    state.busy = true;
    render();
    try {
      if (existing) {
        await request(`Subscriptions/${encodeURIComponent(property(existing, "id"))}`, "DELETE", undefined, false);
        showToast("已取消订阅");
      } else {
        await request("Subscriptions", "POST", {
          targetType,
          targetId,
          targetName,
          scopeType: scopeLibraryId ? 0 : 1,
          scopeLibraryId,
        });
        showToast(targetType === 0 ? "已订阅演员" : "已订阅标签");
      }
    } catch (error) {
      showToast(safeSubscriptionError(error));
    } finally {
      state.busy = false;
      await refreshState();
    }
  }

  /** @param {string} subscriptionId */
  async function deleteSubscription(subscriptionId) {
    if (state.busy) {
      return;
    }

    state.busy = true;
    render();
    try {
      await request(`Subscriptions/${encodeURIComponent(subscriptionId)}`, "DELETE", undefined, false);
      showToast("已取消订阅");
    } catch {
      showToast("取消失败，请稍后重试");
    } finally {
      state.busy = false;
      await refreshState();
    }
  }

  /** @param {string} deliveryId */
  async function retryDelivery(deliveryId) {
    if (state.busy) {
      return;
    }

    state.busy = true;
    render();
    try {
      await request(`Subscriptions/Deliveries/${encodeURIComponent(deliveryId)}/Retry`, "POST", undefined, false);
      showToast("已重新加入投递队列");
    } catch {
      showToast("无法重试；请确认订阅、权限和渠道仍然有效");
    } finally {
      state.busy = false;
      await refreshState();
      if (state.deliveryView === "all") {
        await loadDeliveryPage(state.deliveryPage);
      }
    }
  }

  /** @returns {any[]} */
  function filteredSubscriptions() {
    const categorySubscriptions = state.subscriptions.filter(
      (/** @type {any} */ subscription) => subscriptionCategoryOf(subscription) === state.subscriptionCategory,
    );
    const query = state.subscriptionFilter.trim().toLowerCase();
    if (!query) {
      return categorySubscriptions;
    }

    return categorySubscriptions.filter((/** @type {any} */ subscription) => [
      property(subscription, "targetName"),
      property(subscription, "targetId"),
      property(subscription, "scopeLibraryId"),
    ].some((value) => String(value || "").toLowerCase().includes(query)));
  }

  /** @param {any} subscription */
  function subscriptionCategoryOf(subscription) {
    const value = property(subscription, "targetType");
    const text = String(value ?? "").toLowerCase();
    if (value === 0 || text === "actor") {
      return "actor";
    }

    if (value === 1 || text === "library") {
      return "library";
    }

    return "tag";
  }

  /** @param {string} category */
  function subscriptionCategoryLabel(category) {
    if (category === "actor") {
      return "演员";
    }

    if (category === "library") {
      return "媒体库";
    }

    return "标签";
  }

  /** @param {boolean} enabled */
  async function bulkSetSubscriptionsEnabled(enabled) {
    const subscriptions = filteredSubscriptions().filter(
      (/** @type {any} */ subscription) => booleanValue(property(subscription, "enabled")) !== enabled,
    );
    if (state.busy || subscriptions.length === 0) {
      return;
    }

    state.busy = true;
    render();
    try {
      for (const subscription of subscriptions) {
        const scope = property(subscription, "scopeType");
        await request(`Subscriptions/${encodeURIComponent(property(subscription, "id"))}`, "PUT", {
          scopeType: scope === SCOPE_LIBRARY ? 0 : scope === SCOPE_ALL ? 1 : Number(scope),
          scopeLibraryId: property(subscription, "scopeLibraryId") || null,
          enabled,
        });
      }

      showToast(enabled ? `已启用 ${subscriptions.length} 个订阅` : `已暂停 ${subscriptions.length} 个订阅`);
    } catch {
      showToast("批量操作未全部完成，请刷新后检查");
    } finally {
      state.busy = false;
      await refreshState();
    }
  }

  /** @param {any} subscription */
  async function openSubscriptionEditor(subscription) {
    if (state.busy) {
      return;
    }

    const subscriptionId = String(property(subscription, "id") || "");
    state.busy = true;
    render();
    try {
      const channelIds = await request(`Subscriptions/${encodeURIComponent(subscriptionId)}/Channels`);
      state.subscriptionEditor = {
        id: subscriptionId,
        targetName: property(subscription, "targetName") || "订阅",
        scopeType: property(subscription, "scopeType") === 0 || property(subscription, "scopeType") === SCOPE_LIBRARY ? 0 : 1,
        scopeLibraryId: property(subscription, "scopeLibraryId") || "",
        enabled: booleanValue(property(subscription, "enabled")),
        useDefaultChannels: !Array.isArray(channelIds) || channelIds.length === 0,
        channelIds: Array.isArray(channelIds) ? channelIds.map(String) : [],
      };
    } catch {
      showToast("无法读取订阅设置");
    } finally {
      state.busy = false;
      render();
    }
  }

  /** @param {HTMLFormElement} form */
  async function saveSubscription(form) {
    const editor = state.subscriptionEditor;
    if (!editor || state.busy) {
      return;
    }

    const scopeType = Number(/** @type {HTMLSelectElement} */ (form.querySelector('[name="subscriptionScope"]'))?.value);
    const scopeLibraryId = /** @type {HTMLSelectElement} */ (form.querySelector('[name="subscriptionLibrary"]'))?.value || null;
    const enabled = Boolean(/** @type {HTMLInputElement} */ (form.querySelector('[name="subscriptionEnabled"]'))?.checked);
    const useDefaults = Boolean(/** @type {HTMLInputElement} */ (form.querySelector('[name="subscriptionUseDefaults"]'))?.checked);
    const channelIds = useDefaults
      ? []
      : [...form.querySelectorAll('[name="subscriptionChannel"]:checked')]
          .map((input) => /** @type {HTMLInputElement} */ (input).value);
    if (scopeType === 0 && !scopeLibraryId) {
      showToast("请选择媒体库");
      return;
    }

    if (!useDefaults && channelIds.length === 0) {
      showToast("请选择至少一个通知渠道，或使用默认渠道");
      return;
    }

    state.busy = true;
    render();
    try {
      await request(`Subscriptions/${encodeURIComponent(editor.id)}`, "PUT", {
        scopeType,
        scopeLibraryId: scopeType === 0 ? scopeLibraryId : null,
        enabled,
        channelIds,
      });
      state.subscriptionEditor = null;
      showToast("订阅设置已保存");
    } catch (error) {
      showToast(safeSubscriptionError(error));
    } finally {
      state.busy = false;
      await refreshState();
    }
  }

  /** @param {any | null} channel */

  /** @param {unknown} value */
  function safeHttpsUrl(value) {
    try {
      const url = new URL(String(value || ""));
      return url.protocol === "https:" && !url.username && !url.password ? url.href : "";
    } catch {
      return "";
    }
  }

  /**
   * @param {string} label
   * @param {string} downloadUrl
   * @param {string} description
   * @param {string} buttonLabel
   */
  function createNtfyDownloadCard(label, downloadUrl, description, buttonLabel) {
    const card = element("section", "jfs-download-card");
    card.append(element("h6", "jfs-subheading", label));
    card.append(createLocalQrImage(downloadUrl, `${label}二维码`));
    card.append(element("div", "jfs-muted jfs-qr-status", description));
    const actions = element("div", "jfs-actions");
    const download = element("a", "jfs-button jfs-button-secondary", buttonLabel);
    download.href = downloadUrl;
    download.target = "_blank";
    download.rel = "noopener noreferrer";
    actions.append(download);
    card.append(actions);
    return card;
  }

  /** @param {any | null} channel */
  function openChannelEditor(channel) {
    clearChannelSetupTimer();
    state.channelSetup = null;
    const providers = availableProviders();
    const defaultProvider = providers.find(
      (/** @type {any} */ provider) => providerSetupKind(property(provider, "key")) === "topic_provisioning",
    ) || providers.find(
      (/** @type {any} */ provider) => providerSetupKind(property(provider, "key")) === "qr_pairing",
    ) || providers[0];
    const defaultProviderKey = property(defaultProvider, "key") || "generic_webhook";
    state.channelEditor = channel
      ? {
          id: property(channel, "id"),
          provider: property(channel, "provider") || "generic_webhook",
          name: property(channel, "name") || "",
          notificationSourceName: property(channel, "notificationSourceName") || "Jellyfin",
          privacyLevel: privacyValue(property(channel, "privacyLevel")),
          enabled: booleanValue(property(channel, "enabled")),
          isDefault: booleanValue(property(channel, "isDefault")),
          configHint: property(channel, "configHint") || "",
        }
      : {
          id: null,
          provider: defaultProviderKey,
          name: providerLabel(defaultProviderKey),
          notificationSourceName: "Jellyfin",
          privacyLevel: 1,
          enabled: true,
          isDefault: state.channels.length === 0,
          configHint: "",
        };
    state.confirmDeleteChannelId = null;
    render();
    window.requestAnimationFrame(() => {
      const root = document.getElementById(ROOT_ID);
      const heading = /** @type {HTMLElement | null} */ (root?.querySelector(".jfs-channel-editor-heading"));
      if (!heading) {
        return;
      }

      heading.scrollIntoView({
        behavior: window.matchMedia("(prefers-reduced-motion: reduce)").matches ? "auto" : "smooth",
        block: "start",
      });
      const nameInput = /** @type {HTMLInputElement | null} */ (root?.querySelector('input[name="channelName"]'));
      (nameInput || heading).focus({ preventScroll: true });
      nameInput?.select();
    });
  }

  function clearChannelSetupTimer() {
    if (state.channelSetupTimer !== null) {
      window.clearTimeout(state.channelSetupTimer);
      state.channelSetupTimer = null;
    }
  }

  /** @param {number} seconds */
  function scheduleChannelSetupPoll(seconds) {
    clearChannelSetupTimer();
    if (!state.open || !state.channelSetup || state.channelSetup.status !== "pending") {
      return;
    }

    state.channelSetupTimer = window.setTimeout(
      () => {
        state.channelSetupTimer = null;
        void pollChannelSetup();
      },
      Math.max(10, Number(seconds) || 10) * 1000,
    );
  }

  async function pollChannelSetup() {
    const setup = state.channelSetup;
    if (!setup || setup.status !== "pending" || !state.open) {
      return;
    }

    try {
      const result = await request(
        `Subscriptions/Providers/${encodeURIComponent(setup.provider)}/SetupSessions/${encodeURIComponent(setup.id)}`,
      );
      if (state.channelSetup?.id !== setup.id) {
        return;
      }

      const status = String(property(result, "status") || "pending").toLowerCase();
      if (status === "completed") {
        clearChannelSetupTimer();
        let applicationMessage = "";
        const completedChannelId = String(property(result, "channelId") || "");
        if (setup.applyToAllSubscriptions && completedChannelId) {
          try {
            const updated = await applyChannelToAllSubscriptions(completedChannelId);
            applicationMessage = `；${channelApplicationMessage(updated)}`;
          } catch {
            applicationMessage = "；渠道已保存，但批量应用失败";
          }
        }
        state.channelSetup = null;
        state.channelEditor = null;
        const testErrorCode = property(result, "testErrorCode");
        showToast(testErrorCode
          ? `扫码绑定成功；${safeProviderError({ detail: testErrorCode })}${applicationMessage}`
          : `扫码绑定成功，测试通知已发送${applicationMessage}`);
        await refreshState();
        return;
      }

      if (status === "expired") {
        clearChannelSetupTimer();
        setup.status = "expired";
        render();
        return;
      }

      setup.pollAfterSeconds = Math.max(10, Number(property(result, "pollAfterSeconds")) || 10);
      render();
      scheduleChannelSetupPoll(setup.pollAfterSeconds);
    } catch (error) {
      if (state.channelSetup?.id !== setup.id) {
        return;
      }

      setup.status = "error";
      setup.error = safeProviderError(error);
      render();
    }
  }

  /** @param {boolean} notifyServer */
  async function cancelChannelSetup(notifyServer) {
    const setup = state.channelSetup;
    clearChannelSetupTimer();
    state.channelSetup = null;
    if (notifyServer && setup?.status === "pending") {
      try {
        await request(
          `Subscriptions/Providers/${encodeURIComponent(setup.provider)}/SetupSessions/${encodeURIComponent(setup.id)}`,
          "DELETE",
          undefined,
          false,
        );
      } catch {
        // The server may already have expired or completed the session.
      }
    }
  }

  /** @param {string} text @param {string} successMessage */
  async function copyProvisioningText(text, successMessage) {
    try {
      await navigator.clipboard.writeText(text);
      showToast(successMessage);
    } catch {
      showToast("复制失败，请长按文本手动复制");
    }
  }

  /**
   * @param {string} name
   * @param {string} notificationSourceName
   * @param {number} privacyLevel
   * @param {boolean} isDefault
   * @param {boolean} applyToAllSubscriptions
   */
  async function beginNtfyProvisioning(
    name,
    notificationSourceName,
    privacyLevel,
    isDefault,
    applyToAllSubscriptions,
  ) {
    state.busy = true;
    render();
    let created = false;
    try {
      const result = await request(
        "Subscriptions/Providers/Ntfy/Channels",
        "POST",
        { name, notificationSourceName, privacyLevel, isDefault },
      );
      const channelId = String(property(result, "channelId") || "");
      let applicationMessage = "";
      if (applyToAllSubscriptions && channelId) {
        try {
          const updated = await applyChannelToAllSubscriptions(channelId);
          applicationMessage = channelApplicationMessage(updated);
        } catch {
          applicationMessage = "ntfy 渠道已创建，但批量应用失败";
        }
      }
      state.channelSetup = {
        status: "provisioned",
        provider: "ntfy",
        channelId,
        serverUrl: String(property(result, "serverUrl") || ""),
        topic: String(property(result, "topic") || ""),
        androidDeepLink: String(property(result, "androidDeepLink") || ""),
        webTopicUrl: String(property(result, "webTopicUrl") || ""),
        androidDownloadUrl: safeHttpsUrl(property(result, "androidDownloadUrl")),
        iosDownloadUrl: safeHttpsUrl(property(result, "iosDownloadUrl")),
        requiresReprovisioning: booleanValue(property(result, "requiresReprovisioning")),
      };
      created = true;
      if (applicationMessage) {
        showToast(applicationMessage);
      }
    } catch (error) {
      showToast(safeProviderError(error));
    } finally {
      state.busy = false;
      if (created) {
        await refreshState();
      } else {
        render();
      }
    }
  }

  /** @param {any} channel */
  async function showNtfyProvisioning(channel) {
    if (state.busy) {
      return;
    }

    openChannelEditor(channel);
    state.busy = true;
    render();
    try {
      const channelId = String(property(channel, "id") || "");
      const result = await request(
        `Subscriptions/Providers/Ntfy/Channels/${encodeURIComponent(channelId)}/Provisioning`,
      );
      state.channelSetup = {
        status: "provisioned",
        provider: "ntfy",
        channelId,
        serverUrl: String(property(result, "serverUrl") || ""),
        topic: String(property(result, "topic") || ""),
        androidDeepLink: String(property(result, "androidDeepLink") || ""),
        webTopicUrl: String(property(result, "webTopicUrl") || ""),
        androidDownloadUrl: safeHttpsUrl(property(result, "androidDownloadUrl")),
        iosDownloadUrl: safeHttpsUrl(property(result, "iosDownloadUrl")),
        requiresReprovisioning: booleanValue(property(result, "requiresReprovisioning")),
      };
    } catch (error) {
      state.channelEditor = null;
      showToast(safeProviderError(error));
    } finally {
      state.busy = false;
      render();
    }
  }

  /**
   * @param {string} provider
   * @param {string} name
   * @param {string} notificationSourceName
   * @param {number} privacyLevel
   * @param {boolean} isDefault
   * @param {boolean} applyToAllSubscriptions
   */
  async function beginChannelSetup(
    provider,
    name,
    notificationSourceName,
    privacyLevel,
    isDefault,
    applyToAllSubscriptions,
  ) {
    state.busy = true;
    render();
    try {
      const session = await request(
        `Subscriptions/Providers/${encodeURIComponent(provider)}/SetupSessions`,
        "POST",
        { name, notificationSourceName, privacyLevel, isDefault },
      );
      state.channelSetup = {
        id: String(property(session, "id") || ""),
        provider,
        qrCodeUrl: String(property(session, "qrCodeUrl") || ""),
        expiresAt: property(session, "expiresAt"),
        pollAfterSeconds: Math.max(10, Number(property(session, "pollAfterSeconds")) || 10),
        applyToAllSubscriptions,
        status: "pending",
        error: null,
      };
      render();
      scheduleChannelSetupPoll(state.channelSetup.pollAfterSeconds);
    } catch (error) {
      showToast(safeProviderError(error));
    } finally {
      state.busy = false;
      render();
    }
  }

  /** @param {string} channelId */
  async function applyChannelToAllSubscriptions(channelId) {
    const result = await request(
      `Subscriptions/Channels/${encodeURIComponent(channelId)}/ApplyToAllSubscriptions`,
      "POST",
    );
    return Math.max(0, Number(property(result, "updatedSubscriptions")) || 0);
  }

  /** @param {number} updatedSubscriptions */
  function channelApplicationMessage(updatedSubscriptions) {
    if (state.subscriptions.length === 0) {
      return "当前没有可应用的现有订阅";
    }

    return updatedSubscriptions === 0
      ? "所有现有订阅已包含此渠道"
      : `已新增到 ${updatedSubscriptions} 个现有订阅`;
  }

  /** @param {HTMLFormElement} form */
  async function saveChannel(form) {
    if (state.busy || !state.channelEditor) {
      return;
    }

    const name = /** @type {HTMLInputElement} */ (form.querySelector('[name="channelName"]'))?.value.trim();
    const notificationSourceNameValue = /** @type {HTMLInputElement} */ (
      form.querySelector('[name="channelNotificationSourceName"]')
    )?.value;
    const notificationSourceNameNormalized = notificationSourceName(notificationSourceNameValue);
    const provider = state.channelEditor.id
      ? state.channelEditor.provider
      : /** @type {HTMLSelectElement} */ (form.querySelector('[name="channelProvider"]'))?.value;
    const privacyLevel = Number(/** @type {HTMLSelectElement} */ (form.querySelector('[name="channelPrivacy"]'))?.value);
    const isDefault = Boolean(/** @type {HTMLInputElement} */ (form.querySelector('[name="channelDefault"]'))?.checked);
    const applyToAllSubscriptions = Boolean(/** @type {HTMLInputElement} */ (
      form.querySelector('[name="channelApplyToAllSubscriptions"]')
    )?.checked);
    const enabled = Boolean(/** @type {HTMLInputElement} */ (form.querySelector('[name="channelEnabled"]'))?.checked);
    const editor = state.channelEditor;
    if (!name || !provider) {
      showToast("请填写渠道名称并选择渠道类型");
      return;
    }
    if (!String(notificationSourceNameValue || "").trim() || notificationSourceNameNormalized.length > 32) {
      showToast("通知名称需填写 1–32 个字符");
      return;
    }

    const setupKind = providerSetupKind(provider);
    if (!editor.id && setupKind === "qr_pairing") {
      await beginChannelSetup(
        provider,
        name,
        notificationSourceNameNormalized,
        privacyLevel,
        isDefault,
        applyToAllSubscriptions,
      );
      return;
    }

    if (!editor.id && setupKind === "topic_provisioning") {
      await beginNtfyProvisioning(
        name,
        notificationSourceNameNormalized,
        privacyLevel,
        isDefault,
        applyToAllSubscriptions,
      );
      return;
    }

    const fields = providerFields(provider);
    /** @type {Record<string, string>} */
    const suppliedConfiguration = {};
    for (const field of fields) {
      const key = String(property(field, "key") || "");
      const input = /** @type {HTMLInputElement | null} */ (form.querySelector(`[data-provider-field="${key}"]`));
      const value = input?.value.trim() || "";
      if (value) {
        suppliedConfiguration[key] = value;
      }
    }

    const replacingConfiguration = Object.keys(suppliedConfiguration).length > 0;
    if (!editor.id || replacingConfiguration) {
      const missing = fields.find(
        (/** @type {any} */ field) => booleanValue(property(field, "required"))
          && !suppliedConfiguration[String(property(field, "key"))],
      );
      if (missing) {
        showToast(`请填写${property(missing, "label") || "必填配置"}`);
        return;
      }
    }

    const configuration = replacingConfiguration ? suppliedConfiguration : undefined;

    const body = editor.id
      ? { name, notificationSourceName: notificationSourceNameNormalized, configuration, privacyLevel, enabled, isDefault }
      : { name, notificationSourceName: notificationSourceNameNormalized, provider, configuration, privacyLevel, isDefault };
    state.busy = true;
    render();
    try {
      const savedChannel = await request(
        editor.id ? `Subscriptions/Channels/${encodeURIComponent(editor.id)}` : "Subscriptions/Channels",
        editor.id ? "PUT" : "POST",
        body,
      );
      let applicationMessage = "";
      if (applyToAllSubscriptions) {
        try {
          const updated = await applyChannelToAllSubscriptions(String(property(savedChannel, "id") || editor.id || ""));
          applicationMessage = `；${channelApplicationMessage(updated)}`;
        } catch {
          applicationMessage = "；渠道已保存，但批量应用失败";
        }
      }
      state.channelEditor = null;
      if (editor.id) {
        showToast(`渠道已更新，当前为${privacyLabel(privacyLevel)}${applicationMessage}`);
      } else {
        const savedChannelId = property(savedChannel, "id");
        try {
          await request(`Subscriptions/Channels/${encodeURIComponent(savedChannelId)}/Test`, "POST", undefined, false);
          showToast(`渠道已创建，测试通知已发送${applicationMessage}`);
        } catch (error) {
          showToast(`渠道已创建；${safeProviderError(error)}${applicationMessage}`);
        }
      }
    } catch {
      showToast("渠道保存失败，请检查凭据、地址和权限设置");
    } finally {
      state.busy = false;
      await refreshState();
    }
  }

  /** @param {string} channelId */
  async function testChannel(channelId) {
    if (state.busy) {
      return;
    }

    state.busy = true;
    render();
    try {
      await request(`Subscriptions/Channels/${encodeURIComponent(channelId)}/Test`, "POST", undefined, false);
      showToast("测试通知已发送");
    } catch (error) {
      showToast(safeProviderError(error));
    } finally {
      state.busy = false;
      render();
    }
  }

  /** @param {string} channelId */
  async function deleteChannel(channelId) {
    if (state.busy) {
      return;
    }

    if (state.confirmDeleteChannelId !== channelId) {
      state.confirmDeleteChannelId = channelId;
      render();
      return;
    }

    state.busy = true;
    render();
    try {
      await request(`Subscriptions/Channels/${encodeURIComponent(channelId)}`, "DELETE", undefined, false);
      state.confirmDeleteChannelId = null;
      if (state.channelEditor?.id === channelId) {
        state.channelEditor = null;
      }
      showToast("渠道已删除，历史投递记录已保留");
    } catch {
      showToast("渠道删除失败");
    } finally {
      state.busy = false;
      await refreshState();
    }
  }

  /**
   * @param {string} name
   * @param {string} label
   * @param {string} value
   * @param {string} [type]
   */
  function formField(name, label, value, type = "text") {
    const wrapper = element("label", "jfs-field");
    wrapper.append(element("span", "jfs-field-label", label));
    const input = element("input", "jfs-input");
    input.name = name;
    input.type = type;
    input.value = value;
    wrapper.append(input);
    return wrapper;
  }

  /** @param {string} name @param {string} label @param {boolean} checked */
  function checkboxField(name, label, checked) {
    const wrapper = element("label", "jfs-check");
    const input = element("input", null);
    input.type = "checkbox";
    input.name = name;
    input.checked = checked;
    wrapper.append(input, element("span", null, label));
    return wrapper;
  }

  /** @param {HTMLElement} card */
  function renderChannelEditor(card) {
    const editor = state.channelEditor;
    if (!editor) {
      return;
    }

    const editorHeading = element(
      "h4",
      "jfs-subheading jfs-channel-editor-heading",
      editor.id ? `编辑 ${providerLabel(editor.provider)}` : "添加通知渠道",
    );
    editorHeading.tabIndex = -1;
    card.append(editorHeading);
    const pairing = state.channelSetup;
    if (pairing?.status === "provisioned" && pairing.provider === "ntfy") {
      card.append(element(
        "div",
        "jfs-callout",
        pairing.requiresReprovisioning
          ? "管理员已经更换 ntfy 服务器。请删除此渠道并重新添加，旧订阅地址不会被自动改写。"
          : "ntfy 渠道已创建。服务器主页公开不会列出你的 Topic；Topic 相当于接收密钥，请不要转发给其他人。可在多台自己的设备上订阅。",
      ));
      card.append(element("h5", "jfs-subheading", "第 1 步：安装 ntfy App"));
      const downloadGrid = element("div", "jfs-download-grid");
      if (pairing.androidDownloadUrl) {
        downloadGrid.append(createNtfyDownloadCard(
          "Android",
          pairing.androidDownloadUrl,
          "扫描后从管理员提供的国内地址下载 APK。",
          "下载 Android APK",
        ));
      }
      if (pairing.iosDownloadUrl) {
        downloadGrid.append(createNtfyDownloadCard(
          "iPhone / iPad",
          pairing.iosDownloadUrl,
          "扫描后在 App Store 安装 ntfy。",
          "打开 App Store",
        ));
      }
      card.append(downloadGrid);
      card.append(element(
        "div",
        "jfs-muted",
        "Android 首次直接安装 APK 时，系统可能要求允许浏览器安装未知应用。安装完成后可关闭该权限。",
      ));
      card.append(element("h5", "jfs-subheading", "第 2 步：订阅此渠道"));
      card.append(createLocalQrImage(pairing.androidDeepLink, "ntfy Android 一键订阅二维码"));
      card.append(element("div", "jfs-muted jfs-qr-status", "Android 手机安装 ntfy 后扫描二维码即可订阅"));
      card.append(element("div", "jfs-field-label", "服务器地址"));
      card.append(element("code", "jfs-secret-value", pairing.serverUrl));
      card.append(element("div", "jfs-field-label", "Topic"));
      card.append(element("code", "jfs-secret-value", pairing.topic));
      const copyActions = element("div", "jfs-actions");
      const copyServer = element("button", "jfs-button jfs-button-secondary", "复制服务器地址");
      copyServer.type = "button";
      copyServer.addEventListener("click", () => void copyProvisioningText(pairing.serverUrl, "服务器地址已复制"));
      copyActions.append(copyServer);
      const copyTopic = element("button", "jfs-button jfs-button-secondary", "复制 Topic");
      copyTopic.type = "button";
      copyTopic.addEventListener("click", () => void copyProvisioningText(pairing.topic, "Topic 已复制"));
      copyActions.append(copyTopic);
      card.append(copyActions);
      card.append(element(
        "div",
        "jfs-muted",
        "Android：安装 ntfy 后点击“一键订阅”。iPhone：在 ntfy App 中先把服务器设为上面的地址，再添加 Topic。",
      ));
      const actions = element("div", "jfs-actions");
      const android = element("a", "jfs-button", "Android 一键订阅");
      android.href = pairing.androidDeepLink;
      actions.append(android);
      const web = element("a", "jfs-button jfs-button-secondary", "打开 ntfy 网页");
      web.href = pairing.webTopicUrl;
      web.target = "_blank";
      web.rel = "noopener noreferrer";
      actions.append(web);
      if (!pairing.requiresReprovisioning) {
        const test = element("button", "jfs-button jfs-button-secondary", "我已订阅，发送测试");
        test.type = "button";
        test.disabled = state.busy;
        test.addEventListener("click", () => void testChannel(pairing.channelId));
        actions.append(test);
      }
      const done = element("button", "jfs-button jfs-button-secondary", "完成");
      done.type = "button";
      done.addEventListener("click", () => {
        state.channelSetup = null;
        state.channelEditor = null;
        render();
      });
      actions.append(done);
      card.append(actions);
      return;
    }
    if (!editor.id && pairing) {
      const statusText = pairing.status === "expired"
        ? "二维码已过期，请取消后重新生成。"
        : pairing.status === "error"
          ? pairing.error || "查询扫码结果失败，请重试。"
          : "请使用微信扫描二维码并关注通知应用。识别到你的 WxPusher UID 后，渠道会自动保存。";
      card.append(element("div", "jfs-callout", statusText));
      if (pairing.status === "pending") {
        try {
          const qrUrl = new URL(pairing.qrCodeUrl);
          if (qrUrl.protocol === "https:" && qrUrl.hostname === "wxpusher.zjiecode.com") {
            const image = element("img", "jfs-qr");
            image.src = qrUrl.href;
            image.alt = "WxPusher 绑定二维码";
            image.referrerPolicy = "no-referrer";
            card.append(image);
          }
        } catch {
          card.append(element("div", "jfs-muted", "二维码地址无效，请取消后重试。"));
        }
        const expiresAt = formatDateTime(pairing.expiresAt);
        card.append(element(
          "div",
          "jfs-muted jfs-qr-status",
          expiresAt ? `等待扫码；二维码有效至 ${expiresAt}` : "等待扫码确认",
        ));
        scheduleChannelSetupPoll(pairing.pollAfterSeconds);
      }

      const pairingActions = element("div", "jfs-actions");
      if (pairing.status === "error") {
        const retry = element("button", "jfs-button", "重试查询");
        retry.type = "button";
        retry.addEventListener("click", () => {
          pairing.status = "pending";
          pairing.error = null;
          render();
          void pollChannelSetup();
        });
        pairingActions.append(retry);
      }
      const cancelPairing = element("button", "jfs-button jfs-button-secondary", "取消绑定");
      cancelPairing.type = "button";
      cancelPairing.addEventListener("click", () => {
        void cancelChannelSetup(true).then(() => {
          state.channelEditor = null;
          render();
        });
      });
      pairingActions.append(cancelPairing);
      card.append(pairingActions);
      return;
    }
    if (!editor.id) {
      card.append(element(
        "div",
        "jfs-callout",
        "配置步骤：选择渠道 → 确认隐私预览 → 填写凭据或完成扫码 → 自动发送固定测试消息。测试结果会显示在渠道健康状态中。",
      ));
    }
    if (editor.id && editor.configHint) {
      card.append(element("div", "jfs-muted", `当前目标：${editor.configHint}。URL 和认证留空会保留现有加密配置。`));
    }

    const form = element("form", "jfs-form");
    const nameField = formField("channelName", "渠道名称", editor.name);
    const nameInput = /** @type {HTMLInputElement} */ (nameField.querySelector("input"));
    form.append(nameField);
    const sourceNameField = formField(
      "channelNotificationSourceName",
      "通知名称",
      editor.notificationSourceName,
    );
    const sourceNameInput = /** @type {HTMLInputElement} */ (sourceNameField.querySelector("input"));
    sourceNameInput.maxLength = 32;
    sourceNameInput.placeholder = "Jellyfin";
    sourceNameField.append(element(
      "span",
      "jfs-muted",
      "显示在通知标题开头；例如填写“我的影院”，标题将显示为“我的影院 演员订阅”。",
    ));
    form.append(sourceNameField);
    let providerSelect = null;
    if (!editor.id) {
      const providerWrapper = element("label", "jfs-field");
      providerWrapper.append(element("span", "jfs-field-label", "渠道类型"));
      providerSelect = element("select", "jfs-select");
      providerSelect.name = "channelProvider";
      const providers = visibleProviders();
      for (const descriptor of providers) {
        const value = String(property(descriptor, "key"));
        const displayName = property(descriptor, "displayName") || value;
        const available = booleanValue(property(descriptor, "available"));
        let optionLabel = value.toLowerCase() === "ntfy"
          ? `${displayName}（推荐 · 配置最简单）`
          : displayName;
        if (!available) {
          optionLabel += "（管理员尚未配置）";
        }
        const option = element("option", null, optionLabel);
        option.value = value;
        option.disabled = !available;
        option.selected = value === editor.provider;
        providerSelect.append(option);
      }
      providerWrapper.append(providerSelect);
      const adminSetupProviders = providers
        .filter((/** @type {any} */ descriptor) => (
          String(property(descriptor, "availabilityReason") || "") === "admin_setup_required"
        ))
        .map((/** @type {any} */ descriptor) => property(descriptor, "displayName") || property(descriptor, "key"));
      if (adminSetupProviders.length > 0) {
        providerWrapper.append(element(
          "span",
          "jfs-muted",
          `${adminSetupProviders.join("、")} 尚未由管理员配置；请先在控制台 → 插件 → Jellyfin SubNotify 中完成服务器级配置。`,
        ));
      }
      form.append(providerWrapper);
    }
    const providerFieldHost = element("div", null);
    form.append(providerFieldHost);
    let previousProvider = providerSelect?.value || editor.provider;
    /** @type {HTMLButtonElement | null} */
    let saveButton = null;
    const renderProviderFields = () => {
      providerFieldHost.replaceChildren();
      const currentProvider = providerSelect?.value || editor.provider;
      const setupKind = providerSetupKind(currentProvider);
      if (!editor.id && setupKind === "qr_pairing") {
        providerFieldHost.append(element(
          "div",
          "jfs-callout",
          "无需填写 UID。下一步会生成 WxPusher 二维码；扫码后仅把你的 UID 加密保存到当前 Jellyfin 账号。",
        ));
      }
      if (!editor.id && setupKind === "topic_provisioning") {
        providerFieldHost.append(element(
          "div",
          "jfs-callout",
          "推荐新手使用：管理员已配置好推送服务，你无需申请第三方账号、Token 或填写 ntfy Topic。生成渠道后安装 ntfy App，再扫描订阅二维码即可接收通知。",
        ));
      }
      for (const descriptor of providerFields(currentProvider)) {
        const key = String(property(descriptor, "key"));
        const required = booleanValue(property(descriptor, "required"));
        const label = String(property(descriptor, "label") || key)
          + (editor.id && required ? "（填写后替换，留空保留）" : "");
        const field = formField(
          `provider_${key}`,
          label,
          "",
          property(descriptor, "inputType") || "text",
        );
        const input = /** @type {HTMLInputElement} */ (field.querySelector("input"));
        input.dataset.providerField = key;
        input.placeholder = property(descriptor, "placeholder") || "";
        input.required = !editor.id && required;
        if (booleanValue(property(descriptor, "secret"))) {
          input.autocomplete = "new-password";
        }

        const helpText = property(descriptor, "helpText");
        if (helpText) {
          field.append(element("span", "jfs-muted", helpText));
        }

        providerFieldHost.append(field);
      }

      if (!editor.id && nameInput.value === providerLabel(previousProvider)) {
        nameInput.value = providerLabel(currentProvider);
      }

      if (!editor.id && setupKind !== "form" && previousProvider !== currentProvider) {
        privacy.value = "1";
        renderPrivacyPreview(privacyPreview, privacy.value, sourceNameInput.value);
      }

      if (saveButton && !editor.id) {
        saveButton.textContent = setupKind === "qr_pairing"
          ? "生成绑定二维码"
          : setupKind === "topic_provisioning" ? "生成 ntfy 订阅" : "创建渠道";
      }

      previousProvider = currentProvider;
    };
    const privacyWrapper = element("label", "jfs-field");
    privacyWrapper.append(element("span", "jfs-field-label", "通知内容"));
    const privacy = element("select", "jfs-select");
    privacy.name = "channelPrivacy";
    for (const [value, label] of [["0", "标准通知"], ["1", "隐私通知"]]) {
      const option = element("option", null, label);
      option.value = value;
      option.selected = Number(value) === editor.privacyLevel;
      privacy.append(option);
    }
    privacyWrapper.append(privacy);
    form.append(privacyWrapper);
    const privacyPreview = element("div", "jfs-notification-preview");
    privacyPreview.setAttribute("role", "status");
    privacyPreview.setAttribute("aria-live", "polite");
    renderPrivacyPreview(privacyPreview, privacy.value, sourceNameInput.value);
    privacy.addEventListener("change", () => {
      renderPrivacyPreview(privacyPreview, privacy.value, sourceNameInput.value);
    });
    sourceNameInput.addEventListener("input", () => {
      renderPrivacyPreview(privacyPreview, privacy.value, sourceNameInput.value);
    });
    providerSelect?.addEventListener("change", renderProviderFields);
    renderProviderFields();
    form.append(privacyPreview);
    form.append(element(
      "div",
      "jfs-muted",
      "“发送测试”固定发送无媒体信息的安全消息；隐私等级只作用于订阅命中的真实入库通知。保存后请以渠道卡片上的等级徽标为准。",
    ));
    form.append(checkboxField("channelDefault", "作为默认通知渠道", editor.isDefault));
    form.append(checkboxField(
      "channelApplyToAllSubscriptions",
      "应用到所有已订阅",
      false,
    ));
    form.append(element(
      "div",
      "jfs-muted",
      "保存后会把此渠道加入当前账号的全部现有订阅，保留已选的其他渠道；不影响其他用户或以后新建的订阅。",
    ));
    if (editor.id) {
      form.append(checkboxField("channelEnabled", "启用此渠道", editor.enabled));
    }

    const actions = element("div", "jfs-actions");
    const saveLabel = editor.id
      ? "保存渠道"
      : providerSetupKind(providerSelect?.value || editor.provider) === "qr_pairing"
        ? "生成绑定二维码"
        : providerSetupKind(providerSelect?.value || editor.provider) === "topic_provisioning"
          ? "生成 ntfy 订阅"
          : "创建渠道";
    const save = element("button", "jfs-button", saveLabel);
    saveButton = save;
    save.type = "submit";
    save.disabled = state.busy;
    actions.append(save);
    const cancel = element("button", "jfs-button jfs-button-secondary", "取消");
    cancel.type = "button";
    cancel.addEventListener("click", () => {
      void cancelChannelSetup(true);
      state.channelEditor = null;
      render();
    });
    actions.append(cancel);
    form.append(actions);
    form.addEventListener("submit", (/** @type {SubmitEvent} */ event) => {
      event.preventDefault();
      void saveChannel(form);
    });
    card.append(form);
  }

  /** @param {HTMLElement} card */

  /** @param {HTMLElement} card */
  function renderSubscriptionEditor(card) {
    const editor = state.subscriptionEditor;
    if (!editor) {
      return;
    }

    const wrapper = element("div", "jfs-inline-editor");
    const heading = element("h4", "jfs-subheading jfs-subscription-editor-heading", `编辑：${editor.targetName}`);
    heading.tabIndex = -1;
    wrapper.append(heading);
    const form = element("form", "jfs-form");

    const scopeWrapper = element("label", "jfs-field");
    scopeWrapper.append(element("span", "jfs-field-label", "作用范围"));
    const scope = element("select", "jfs-select");
    scope.name = "subscriptionScope";
    for (const [value, label] of [["1", "所有有权访问的媒体库"], ["0", "指定媒体库"]]) {
      const option = element("option", null, label);
      option.value = value;
      option.selected = Number(value) === editor.scopeType;
      scope.append(option);
    }
    scopeWrapper.append(scope);
    form.append(scopeWrapper);

    const libraryWrapper = element("label", "jfs-field");
    libraryWrapper.append(element("span", "jfs-field-label", "媒体库"));
    const library = element("select", "jfs-select");
    library.name = "subscriptionLibrary";
    const placeholder = element("option", null, "请选择媒体库");
    placeholder.value = "";
    library.append(placeholder);
    for (const item of state.libraries) {
      const option = element("option", null, item.name);
      option.value = item.id;
      option.selected = normalizeId(item.id) === normalizeId(editor.scopeLibraryId);
      library.append(option);
    }
    libraryWrapper.append(library);
    form.append(libraryWrapper);
    form.append(element(
      "div",
      "jfs-callout",
      "演员或标签使用“指定媒体库”时，目标必须确实存在于该媒体库；服务端会在保存时重新验证，避免订阅到无效范围。",
    ));
    const syncScope = () => {
      library.disabled = scope.value !== "0";
    };
    scope.addEventListener("change", syncScope);
    syncScope();

    form.append(checkboxField("subscriptionEnabled", "启用此订阅", editor.enabled));
    const defaults = checkboxField("subscriptionUseDefaults", "使用我的默认通知渠道", editor.useDefaultChannels);
    form.append(defaults);
    if (state.channels.length > 0) {
      const channelGroup = element("div", "jfs-field");
      channelGroup.append(element("span", "jfs-field-label", "渠道覆盖"));
      for (const channel of state.channels) {
        const checkbox = checkboxField(
          "subscriptionChannel",
          property(channel, "name") || "通知渠道",
          editor.channelIds.some((/** @type {string} */ id) => normalizeId(id) === normalizeId(property(channel, "id"))),
        );
        /** @type {HTMLInputElement} */ (checkbox.querySelector("input")).value = property(channel, "id");
        channelGroup.append(checkbox);
      }
      form.append(channelGroup);
      const syncChannels = () => {
        const disabled = /** @type {HTMLInputElement} */ (defaults.querySelector("input")).checked;
        for (const checkbox of channelGroup.querySelectorAll("input")) {
          checkbox.disabled = disabled;
        }
      };
      defaults.querySelector("input").addEventListener("change", syncChannels);
      syncChannels();
    }

    const actions = element("div", "jfs-actions");
    const save = element("button", "jfs-button", "保存订阅");
    save.type = "submit";
    save.disabled = state.busy;
    actions.append(save);
    const cancel = element("button", "jfs-button jfs-button-secondary", "取消编辑");
    cancel.type = "button";
    cancel.addEventListener("click", () => {
      state.subscriptionEditor = null;
      render();
    });
    actions.append(cancel);
    form.append(actions);
    form.addEventListener("submit", (/** @type {SubmitEvent} */ event) => {
      event.preventDefault();
      void saveSubscription(form);
    });
    wrapper.append(form);
    card.append(wrapper);
  }

  /** @param {HTMLElement} root */

  /** @param {HTMLElement} host @param {any[]} deliveries */
  function appendDeliveryList(host, deliveries) {
    const deliveryList = element("div", "jfs-list");
    for (const delivery of deliveries) {
      const item = element("div", "jfs-item");
      const heading = element("div", "jfs-row");
      const matchedIds = Array.isArray(property(delivery, "matchedSubscriptionIds"))
        ? property(delivery, "matchedSubscriptionIds")
        : [];
      const matchedNames = matchedIds
        .map((/** @type {any} */ id) => state.subscriptions.find(
          (/** @type {any} */ subscription) => normalizeId(property(subscription, "id")) === normalizeId(id),
        ))
        .filter(Boolean)
        .map((/** @type {any} */ subscription) => property(subscription, "targetName"));
      heading.append(element(
        "strong",
        null,
        `${matchedNames.join("、") || "已删除或变更的订阅"} → ${property(delivery, "channelName") || "通知渠道"}`,
      ));
      heading.append(element("span", "jfs-badge", deliveryStatusLabel(property(delivery, "status"))));
      item.append(heading);
      const createdAt = formatDateTime(property(delivery, "createdAt"));
      if (createdAt) {
        item.append(element("div", "jfs-muted", `创建时间：${createdAt} · 已尝试 ${property(delivery, "attemptCount") || 0} 次`));
      }

      const errorCode = property(delivery, "errorCode");
      if (errorCode) {
        item.append(element("div", "jfs-callout", deliveryErrorLabel(errorCode)));
      }

      const nextAttemptAt = formatDateTime(property(delivery, "nextAttemptAt"));
      if (nextAttemptAt && (Number(property(delivery, "status")) === 3
          || String(property(delivery, "status")).toLowerCase() === "retry")) {
        item.append(element("div", "jfs-muted", `下次自动重试：${nextAttemptAt}`));
      }

      if (booleanValue(property(delivery, "canRetry"))) {
        const actions = element("div", "jfs-actions");
        const retry = element("button", "jfs-button jfs-button-secondary", "重新投递");
        retry.type = "button";
        retry.disabled = state.busy;
        retry.addEventListener("click", () => void retryDelivery(String(property(delivery, "id"))));
        actions.append(retry);
        item.append(actions);
      }

      deliveryList.append(item);
    }

    host.append(deliveryList);
  }

  /** @returns {HTMLElement} */
  function createRecentDeliveryCard() {
    const card = element("section", "jfs-card");
    const header = element("div", "jfs-row");
    header.append(element("h3", "jfs-card-title", "最近投递"));
    if (state.deliveries.length > 0) {
      const showAll = element("button", "jfs-button jfs-button-secondary", "查看全部");
      showAll.type = "button";
      showAll.addEventListener("click", () => void openDeliveryHistory());
      header.append(showAll);
    }
    card.append(header);
    card.append(element(
      "div",
      "jfs-muted",
      "这里只显示最近 5 条；完整历史在“查看全部”中按页加载，不显示媒体标题。",
    ));
    if (state.deliveries.length === 0) {
      card.append(element("div", "jfs-muted", "还没有投递记录。新增媒体命中订阅后会显示在这里。"));
    } else {
      appendDeliveryList(card, state.deliveries);
    }
    return card;
  }

  /** @param {HTMLElement} panel */
  function renderDeliveryHistoryPage(panel) {
    const card = element("section", "jfs-card");
    const summary = element("div", "jfs-row");
    summary.append(element("h3", "jfs-card-title", `第 ${state.deliveryPage + 1} 页`));
    summary.append(element("span", "jfs-muted", `每页 ${DELIVERY_PAGE_SIZE} 条`));
    card.append(summary);
    card.append(element(
      "div",
      "jfs-muted",
      "按创建时间从新到旧显示；使用分页避免历史记录增长后拖慢页面。",
    ));

    if (state.deliveryPageLoading) {
      card.append(element("div", "jfs-muted", "正在加载投递记录…"));
    } else if (state.deliveryPageRows.length === 0) {
      card.append(element("div", "jfs-muted", state.deliveryPage === 0 ? "还没有投递记录。" : "这一页没有投递记录。"));
    } else {
      appendDeliveryList(card, state.deliveryPageRows);
    }

    const navigation = element("div", "jfs-actions");
    const previous = element("button", "jfs-button jfs-button-secondary", "上一页");
    previous.type = "button";
    previous.disabled = state.deliveryPageLoading || state.deliveryPage === 0;
    previous.addEventListener("click", () => void loadDeliveryPage(state.deliveryPage - 1));
    navigation.append(previous);
    const next = element("button", "jfs-button jfs-button-secondary", "下一页");
    next.type = "button";
    next.disabled = state.deliveryPageLoading || !state.deliveryPageHasNext;
    next.addEventListener("click", () => void loadDeliveryPage(state.deliveryPage + 1));
    navigation.append(next);
    card.append(navigation);
    panel.append(card);
  }

  /** @param {HTMLElement} root */
  function renderPanel(root) {
    const showingAllDeliveries = state.deliveryView === "all";
    const backdrop = element("div", "jfs-backdrop");
    backdrop.addEventListener("click", (/** @type {MouseEvent} */ event) => {
      if (event.target === backdrop) {
        state.open = false;
        clearChannelSetupTimer();
        render();
      }
    });
    const panel = element("section", "jfs-panel");
    panel.setAttribute("role", "dialog");
    panel.setAttribute("aria-modal", "true");
    panel.setAttribute("aria-label", showingAllDeliveries ? "全部投递" : "我的订阅");
    const header = element("header", "jfs-header");
    if (showingAllDeliveries) {
      const back = element("button", "jfs-button jfs-button-secondary", "返回");
      back.type = "button";
      back.addEventListener("click", () => {
        state.deliveryView = "main";
        render();
      });
      header.append(back);
    }
    header.append(element("h2", "jfs-title", showingAllDeliveries ? "全部投递" : "我的订阅"));
    const close = element("button", "jfs-close", "×");
    close.type = "button";
    close.setAttribute("aria-label", "关闭");
    close.addEventListener("click", () => {
      state.open = false;
      clearChannelSetupTimer();
      render();
    });
    header.append(close);
    panel.append(header);

    if (showingAllDeliveries) {
      renderDeliveryHistoryPage(panel);
      backdrop.append(panel);
      root.append(backdrop);
      return;
    }

    const contextCard = element("section", "jfs-card");
    contextCard.append(element("h3", "jfs-card-title", "当前页面"));
    if (state.context?.kind === "library") {
      const row = element("div", "jfs-row");
      const text = element("div", null);
      text.append(element("div", null, state.context.name));
      text.append(element("div", "jfs-muted", "媒体库订阅"));
      row.append(text);
      const existing = state.subscriptions.find((/** @type {any} */ item) => isLibrarySubscription(item, state.context.id));
      const toggle = element("button", `jfs-button${existing ? " jfs-button-secondary" : ""}`, existing ? "取消订阅" : "订阅媒体库");
      toggle.type = "button";
      toggle.disabled = state.busy;
      toggle.addEventListener("click", toggleCurrentLibrary);
      row.append(toggle);
      contextCard.append(row);
    } else if (state.context?.kind === "actor" || state.context?.kind === "tag") {
      const targetType = state.context.kind === "actor" ? 0 : 2;
      const existing = state.subscriptions.find(
        (/** @type {any} */ item) => isTargetSubscription(item, targetType, state.context.id, state.context.libraryId),
      );
      const row = element("div", "jfs-row");
      const text = element("div", null);
      text.append(element("div", null, state.context.name));
      text.append(element(
        "div",
        "jfs-muted",
        `${state.context.kind === "actor" ? "演员订阅" : "标签订阅"} · ${state.context.libraryName || "全部授权媒体库"}`,
      ));
      row.append(text);
      const toggle = element("button", `jfs-button${existing ? " jfs-button-secondary" : ""}`, existing ? "取消订阅" : "订阅");
      toggle.type = "button";
      toggle.disabled = state.busy;
      toggle.addEventListener(
        "click",
        () => void toggleTarget(targetType, state.context.id, state.context.name, state.context.libraryId),
      );
      row.append(toggle);
      contextCard.append(row);
    } else if (state.context?.kind === "item") {
      contextCard.append(element("div", null, state.context.name));
      if (state.context.libraryName) {
        contextCard.append(element("div", "jfs-muted", `默认范围：${state.context.libraryName}`));
      }
      if (state.context.people.length > 0) {
        contextCard.append(element("h4", "jfs-subheading", "演员"));
        const actorTargets = element("div", "jfs-targets");
        for (const actor of state.context.people) {
          const active = state.subscriptions.some(
            (/** @type {any} */ item) => isTargetSubscription(item, 0, actor.id, state.context.libraryId),
          );
          const button = element("button", "jfs-target-button", `${active ? "✓ " : "+ "}${actor.name}`);
          button.type = "button";
          button.dataset.active = String(active);
          button.disabled = state.busy;
          button.addEventListener("click", () => void toggleTarget(0, actor.id, actor.name, state.context.libraryId));
          actorTargets.append(button);
        }
        contextCard.append(actorTargets);
      }

      if (state.context.tags.length > 0) {
        contextCard.append(element("h4", "jfs-subheading", "标签"));
        const tagTargets = element("div", "jfs-targets");
        for (const tag of state.context.tags) {
          const active = state.subscriptions.some(
            (/** @type {any} */ item) => isTargetSubscription(item, 2, tag.id, state.context.libraryId),
          );
          const button = element("button", "jfs-target-button", `${active ? "✓ " : "+ "}${tag.name}`);
          button.type = "button";
          button.dataset.active = String(active);
          button.disabled = state.busy;
          button.addEventListener("click", () => void toggleTarget(2, tag.id, tag.name, state.context.libraryId));
          tagTargets.append(button);
        }
        contextCard.append(tagTargets);
      }

      if (state.context.people.length === 0 && state.context.tags.length === 0) {
        contextCard.append(element("div", "jfs-muted", "这个媒体项目没有可订阅的演员或标签。"));
      }
    } else {
      contextCard.append(element("div", "jfs-muted", "进入媒体库、演员或媒体详情页，可在这里快速订阅。"));
    }
    panel.append(contextCard);

    const channelCard = element("section", "jfs-card");
    const channelHeader = element("div", "jfs-row");
    channelHeader.append(element("h3", "jfs-card-title", `通知渠道（${state.channels.length}）`));
    const editorOpen = Boolean(state.channelEditor);
    const addChannel = element("button", "jfs-button", editorOpen ? "收起" : "添加渠道");
    addChannel.type = "button";
    addChannel.disabled = state.busy;
    addChannel.setAttribute("aria-expanded", String(editorOpen));
    addChannel.addEventListener("click", () => {
      if (state.channelEditor) {
        clearChannelSetupTimer();
        state.channelSetup = null;
        state.channelEditor = null;
        render();
        return;
      }

      openChannelEditor(null);
    });
    channelHeader.append(addChannel);
    channelCard.append(channelHeader);
    renderChannelEditor(channelCard);
    if (state.channels.length === 0) {
      channelCard.append(element("div", "jfs-muted", "尚未配置通知渠道；订阅可以保存，但暂时不会外发通知。"));
    } else {
      const channelList = element("div", "jfs-list");
      for (const channel of state.channels) {
        const channelId = String(property(channel, "id"));
        const item = element("div", "jfs-item");
        const heading = element("div", "jfs-row");
        heading.append(element("strong", null, property(channel, "name") || "未命名渠道"));
        heading.append(element("span", "jfs-muted", booleanValue(property(channel, "enabled")) ? "已启用" : "已停用"));
        item.append(heading);
        const hint = property(channel, "configHint");
        if (hint) {
          item.append(element("div", "jfs-muted", hint));
        }
        const badges = element("div", null);
        const channelProvider = String(property(channel, "provider") || "").toLowerCase();
        badges.append(element("span", "jfs-badge", providerLabel(channelProvider)));
        if (channelProvider === "ntfy") {
          badges.append(element("span", "jfs-badge jfs-badge-recommended", "推荐渠道"));
        }
        badges.append(element(
          "span",
          "jfs-badge",
          `通知名：${notificationSourceName(property(channel, "notificationSourceName"))}`,
        ));
        badges.append(element("span", "jfs-badge", privacyLabel(property(channel, "privacyLevel"))));
        if (booleanValue(property(channel, "enabled"))) {
          badges.append(element("span", "jfs-badge", healthLabel(property(channel, "healthStatus"))));
        }
        if (booleanValue(property(channel, "isDefault"))) {
          badges.append(element("span", "jfs-badge", "默认渠道"));
        }
        item.append(badges);
        const lastTestAt = formatDateTime(property(channel, "lastTestAt"));
        if (lastTestAt) {
          item.append(element("div", "jfs-muted", `最后测试：${lastTestAt}`));
        }
        const lastErrorCode = property(channel, "lastErrorCode");
        if (lastErrorCode) {
          item.append(element("div", "jfs-muted", safeProviderError({ detail: lastErrorCode })));
        }
        const actions = element("div", "jfs-actions");
        if (channelProvider === "ntfy") {
          const provisioning = element("button", "jfs-button jfs-button-secondary", "订阅信息");
          provisioning.type = "button";
          provisioning.disabled = state.busy;
          provisioning.addEventListener("click", () => void showNtfyProvisioning(channel));
          actions.append(provisioning);
        }
        const edit = element("button", "jfs-button jfs-button-secondary", "编辑");
        edit.type = "button";
        edit.disabled = state.busy;
        edit.addEventListener("click", () => openChannelEditor(channel));
        actions.append(edit);
        const test = element("button", "jfs-button jfs-button-secondary", "发送测试");
        test.type = "button";
        test.disabled = state.busy || !booleanValue(property(channel, "enabled"));
        test.addEventListener("click", () => void testChannel(channelId));
        actions.append(test);
        const deleting = state.confirmDeleteChannelId === channelId;
        const remove = element(
          "button",
          deleting ? "jfs-button jfs-button-danger" : "jfs-button jfs-button-secondary",
          deleting ? "确认删除" : "删除",
        );
        remove.type = "button";
        remove.disabled = state.busy;
        remove.addEventListener("click", () => void deleteChannel(channelId));
        actions.append(remove);
        if (deleting) {
          const keep = element("button", "jfs-button jfs-button-secondary", "保留");
          keep.type = "button";
          keep.addEventListener("click", () => {
            state.confirmDeleteChannelId = null;
            render();
          });
          actions.append(keep);
        }
        item.append(actions);
        channelList.append(item);
      }
      channelCard.append(channelList);
    }
    panel.append(channelCard);

    const subscriptionsCard = element("section", "jfs-card");
    const visibleSubscriptions = filteredSubscriptions();
    const categoryLabel = subscriptionCategoryLabel(state.subscriptionCategory);
    const categorySubscriptions = state.subscriptions.filter(
      (/** @type {any} */ subscription) => subscriptionCategoryOf(subscription) === state.subscriptionCategory,
    );
    subscriptionsCard.append(element("h3", "jfs-card-title", `订阅管理（${state.subscriptions.length}）`));
    if (state.subscriptions.length === 0) {
      subscriptionsCard.append(element("div", "jfs-muted", "还没有订阅。"));
    } else {
      const categoryActions = element("div", "jfs-actions");
      for (const [category, label] of [["actor", "演员"], ["tag", "标签"], ["library", "媒体库"]]) {
        const count = state.subscriptions.filter(
          (/** @type {any} */ subscription) => subscriptionCategoryOf(subscription) === category,
        ).length;
        const active = state.subscriptionCategory === category;
        const categoryButton = element(
          "button",
          active ? "jfs-button" : "jfs-button jfs-button-secondary",
          `${label}（${count}）`,
        );
        categoryButton.type = "button";
        categoryButton.setAttribute("aria-pressed", active ? "true" : "false");
        categoryButton.addEventListener("click", () => {
          if (state.subscriptionCategory === category) {
            return;
          }

          state.subscriptionCategory = category;
          state.subscriptionFilter = "";
          state.subscriptionEditor = null;
          render();
        });
        categoryActions.append(categoryButton);
      }
      subscriptionsCard.append(categoryActions);

      const filterForm = element("form", "jfs-form");
      const filterField = formField(
        "subscriptionFilter",
        `搜索${categoryLabel}名称或 ID`,
        state.subscriptionFilter,
        "search",
      );
      filterForm.append(filterField);
      const filterActions = element("div", "jfs-actions");
      const applyFilter = element("button", "jfs-button jfs-button-secondary", "筛选");
      applyFilter.type = "submit";
      filterActions.append(applyFilter);
      if (state.subscriptionFilter) {
        const clearFilter = element("button", "jfs-button jfs-button-secondary", "清除筛选");
        clearFilter.type = "button";
        clearFilter.addEventListener("click", () => {
          state.subscriptionFilter = "";
          render();
        });
        filterActions.append(clearFilter);
      }

      const pauseVisible = element(
        "button",
        "jfs-button jfs-button-secondary",
        state.subscriptionFilter ? "暂停筛选结果" : `暂停${categoryLabel}订阅`,
      );
      pauseVisible.type = "button";
      pauseVisible.disabled = state.busy || visibleSubscriptions.length === 0;
      pauseVisible.addEventListener("click", () => void bulkSetSubscriptionsEnabled(false));
      filterActions.append(pauseVisible);
      const enableVisible = element(
        "button",
        "jfs-button jfs-button-secondary",
        state.subscriptionFilter ? "启用筛选结果" : `启用${categoryLabel}订阅`,
      );
      enableVisible.type = "button";
      enableVisible.disabled = state.busy || visibleSubscriptions.length === 0;
      enableVisible.addEventListener("click", () => void bulkSetSubscriptionsEnabled(true));
      filterActions.append(enableVisible);
      filterForm.append(filterActions);
      filterForm.addEventListener("submit", (/** @type {SubmitEvent} */ event) => {
        event.preventDefault();
        state.subscriptionFilter = /** @type {HTMLInputElement} */ (filterField.querySelector("input")).value.trim();
        render();
      });
      subscriptionsCard.append(filterForm);

      if (visibleSubscriptions.length === 0) {
        subscriptionsCard.append(element(
          "div",
          "jfs-muted",
          categorySubscriptions.length === 0
            ? `还没有${categoryLabel}订阅。`
            : `没有符合当前筛选条件的${categoryLabel}订阅。`,
        ));
      }

      const list = element("div", "jfs-list");
      for (const subscription of visibleSubscriptions) {
        const row = element("div", "jfs-item");
        const heading = element("div", "jfs-row");
        const label = element("div", null);
        label.append(element("div", null, property(subscription, "targetName") || "未命名订阅"));
        const targetType = property(subscription, "targetType");
        const targetLabel = targetType === 0 || targetType === TARGET_ACTOR
          ? "演员"
          : targetType === 1 || targetType === TARGET_LIBRARY ? "媒体库" : "标签";
        const scopeType = property(subscription, "scopeType");
        const scopeLibrary = state.libraries.find(
          (/** @type {any} */ library) => normalizeId(library.id) === normalizeId(property(subscription, "scopeLibraryId")),
        );
        const scopeLabel = scopeType === 0 || scopeType === SCOPE_LIBRARY
          ? `指定媒体库：${scopeLibrary?.name || "当前库"}`
          : "全部授权媒体库";
        label.append(element("div", "jfs-muted", `${targetLabel} · ${scopeLabel} · ${booleanValue(property(subscription, "enabled")) ? "已启用" : "已停用"}`));
        heading.append(label);
        const status = element("span", "jfs-badge", booleanValue(property(subscription, "enabled")) ? "启用" : "暂停");
        heading.append(status);
        row.append(heading);
        const actions = element("div", "jfs-actions");
        const edit = element("button", "jfs-button jfs-button-secondary", "编辑");
        edit.type = "button";
        edit.disabled = state.busy;
        edit.addEventListener("click", () => void openSubscriptionEditor(subscription));
        actions.append(edit);
        const remove = element("button", "jfs-button jfs-button-secondary", "取消");
        remove.type = "button";
        remove.disabled = state.busy;
        remove.addEventListener("click", () => deleteSubscription(property(subscription, "id")));
        actions.append(remove);
        row.append(actions);
        if (normalizeId(state.subscriptionEditor?.id) === normalizeId(property(subscription, "id"))) {
          renderSubscriptionEditor(row);
        }
        list.append(row);
      }
      subscriptionsCard.append(list);
    }
    panel.append(subscriptionsCard);
    panel.append(createRecentDeliveryCard());
    backdrop.append(panel);
    root.append(backdrop);
  }

  function render() {
    const root = document.getElementById(ROOT_ID);
    if (!root) {
      return;
    }

    const currentPanel = /** @type {HTMLElement | null} */ (root.querySelector(".jfs-panel"));
    const panelScrollTop = currentPanel?.scrollTop ?? null;
    const toast = root.querySelector(".jfs-toast");
    root.replaceChildren();
    if (toast) {
      root.append(toast);
    }

    if (state.open) {
      renderPanel(root);
      const renderedPanel = /** @type {HTMLElement | null} */ (root.querySelector(".jfs-panel"));
      if (renderedPanel && panelScrollTop !== null) {
        renderedPanel.scrollTop = panelScrollTop;
      }
    }
  }

  async function openPanel() {
    state.deliveryView = "main";
    state.open = true;
    render();
    await refreshState();
  }

  function ensureUserMenuEntry() {
    if (!state.mounted || document.getElementById("jellyfin-subscriptions-user-entry")) {
      return;
    }

    const userButton = document.querySelector(
      ".headerUserButton, button[data-action='user'], button[aria-label*='用户'], button[aria-label*='User'], button[title*='用户'], button[title*='User']",
    );
    if (!userButton?.parentElement) {
      return;
    }

    const entry = element("button", "jfs-menu-entry", "🔔");
    entry.id = "jellyfin-subscriptions-user-entry";
    entry.type = "button";
    entry.title = "我的订阅";
    entry.setAttribute("aria-label", "我的订阅");
    entry.addEventListener("click", () => void openPanel());
    userButton.parentElement.insertBefore(entry, userButton);
  }

  /** @param {MouseEvent} event */
  function captureNativeMenuContext(event) {
    const target = event.target instanceof Element ? event.target : null;
    const trigger = target?.closest("button.btnMoreCommands, button[data-action='menu']");
    if (!trigger) {
      return;
    }

    const card = trigger.closest("[data-id][data-type]");
    if (card) {
      state.nativeMenuContext = {
        itemId: card.getAttribute("data-id"),
        itemType: card.getAttribute("data-type"),
      };
    } else {
      state.nativeMenuContext = {
        itemId: getParameterIgnoreCase(getHashParameters(), "id"),
        itemType: null,
      };
    }

    window.setTimeout(() => void ensureNativeActionMenuItem(), 0);
  }

  /** @returns {Promise<any | null>} */
  async function resolveNativeMenuTarget() {
    const context = state.nativeMenuContext;
    if (!context?.itemId) {
      return null;
    }

    const item = await getItem(context.itemId);
    const itemType = property(item, "type") || context.itemType;
    if (itemType === "Person") {
      const currentContext = state.context?.kind === "actor"
        && normalizeId(state.context.id) === normalizeId(property(item, "id"))
        ? state.context
        : null;
      return {
        kind: "actor",
        id: property(item, "id"),
        name: property(item, "name") || "演员",
        scopeLibraryId: currentContext?.libraryId || null,
      };
    }

    if (itemType === "CollectionFolder") {
      return {
        kind: "library",
        id: property(item, "id"),
        name: property(item, "name") || "媒体库",
      };
    }

    return null;
  }

  /** @param {any} target */
  function findNativeMenuSubscription(target) {
    return target.kind === "actor"
      ? state.subscriptions.find(
          (/** @type {any} */ subscription) => isTargetSubscription(
            subscription,
            0,
            target.id,
            target.scopeLibraryId,
          ),
        )
      : state.subscriptions.find(
          (/** @type {any} */ subscription) => isLibrarySubscription(subscription, target.id),
        );
  }

  /** @param {any} target @param {HTMLButtonElement} button */
  async function toggleNativeMenuSubscription(target, button) {
    if (state.busy) {
      return;
    }

    button.disabled = true;
    const label = button.querySelector(".actionSheetItemText");
    if (label) {
      label.textContent = "处理中…";
    }

    if (target.kind === "actor") {
      await toggleTarget(0, target.id, target.name, target.scopeLibraryId);
    } else {
      await toggleLibrary(target.id, target.name);
    }
  }

  async function ensureNativeActionMenuItem() {
    const scrollers = [...document.querySelectorAll(".dialog.actionSheet.opened .actionSheetScroller")];
    for (const scroller of scrollers) {
      if (scroller.querySelector(".jfs-action-menu-item")
          || scroller.getAttribute("data-jfs-subscription-pending") === "true") {
        continue;
      }

      scroller.setAttribute("data-jfs-subscription-pending", "true");
      try {
        const [target, subscriptions] = await Promise.all([
          resolveNativeMenuTarget(),
          request("Subscriptions"),
        ]);
        if (!target || !document.contains(scroller)) {
          continue;
        }

        state.subscriptions = Array.isArray(subscriptions) ? subscriptions : [];
        const existing = findNativeMenuSubscription(target);
        const button = element("button", "listItem listItem-button actionSheetMenuItem emby-button jfs-action-menu-item");
        button.type = "button";
        button.dataset.id = "jfs-toggle-subscription";
        const icon = element(
          "span",
          `actionsheetMenuItemIcon listItemIcon listItemIcon-transparent material-icons ${existing ? "notifications_off" : "notifications"}`,
        );
        icon.setAttribute("aria-hidden", "true");
        const body = element("div", "listItemBody actionsheetListItemBody");
        body.append(element(
          "div",
          "listItemBodyText actionSheetItemText",
          existing
            ? `取消订阅${target.kind === "actor" ? "演员" : "媒体库"}`
            : `订阅${target.kind === "actor" ? "演员" : "媒体库"}`,
        ));
        button.append(icon, body);
        button.addEventListener("click", () => void toggleNativeMenuSubscription(target, button));

        const playlist = scroller.querySelector('[data-id="addtoplaylist"]');
        const insertionPoint = playlist?.nextElementSibling;
        scroller.insertBefore(button, insertionPoint || null);
      } catch {
        // Unsupported or inaccessible action-sheet contexts remain unchanged.
      } finally {
        scroller.removeAttribute("data-jfs-subscription-pending");
      }
    }
  }

  async function mountWhenReady() {
    const userId = currentUserId();
    if (state.mounted || state.mounting || !userId || !document.body) {
      return;
    }

    state.mounting = true;
    try {
      const status = await request("Subscriptions/Status");
      if (!property(status, "enabled") || !property(status, "writeApiReady") || !property(status, "webEnhancerReady")) {
        return;
      }

      if (normalizeId(currentUserId()) !== normalizeId(userId)) {
        return;
      }

      installStyles();
      const root = element("div", null);
      root.id = ROOT_ID;
      root.dataset.version = "0.2.0.2";
      document.body.append(root);
      state.mounted = true;
      state.userId = userId;
      state.context = await resolvePageContext();
      render();
      ensureUserMenuEntry();
      await refreshState();
    } catch {
      // Retry on the next session reconciliation tick.
    } finally {
      state.mounting = false;
    }
  }

  function unmountForUserChange() {
    clearChannelSetupTimer();
    document.getElementById(ROOT_ID)?.remove();
    document.getElementById("jellyfin-subscriptions-user-entry")?.remove();
    for (const menuItem of document.querySelectorAll(".jfs-action-menu-item")) {
      menuItem.remove();
    }

    state.mounted = false;
    state.mounting = false;
    state.userId = null;
    state.open = false;
    state.busy = false;
    state.subscriptions = [];
    state.deliveries = [];
    state.deliveryView = "main";
    state.deliveryPage = 0;
    state.deliveryPageRows = [];
    state.deliveryPageHasNext = false;
    state.deliveryPageLoading = false;
    state.channels = [];
    state.libraries = [];
    state.context = null;
    state.channelEditor = null;
    state.channelSetup = null;
    state.subscriptionEditor = null;
    state.nativeMenuContext = null;
    state.subscriptionCategory = "actor";
    state.subscriptionFilter = "";
  }

  async function reconcileUserSession() {
    const userId = currentUserId();
    if (state.mounted && (!userId || normalizeId(userId) !== normalizeId(state.userId))) {
      unmountForUserChange();
    }

    if (!state.mounted && userId) {
      await mountWhenReady();
    }
  }

  function handleRouteChange() {
    window.setTimeout(async () => {
      await reconcileUserSession();
      if (!state.mounted) {
        return;
      }

      state.context = await resolvePageContext();
      render();
      ensureUserMenuEntry();
    }, 100);
  }

  window.addEventListener("hashchange", handleRouteChange);
  window.addEventListener("popstate", handleRouteChange);
  document.addEventListener("click", captureNativeMenuContext, true);
  const menuObserver = new MutationObserver(() => {
    ensureUserMenuEntry();
    void ensureNativeActionMenuItem();
  });
  if (document.documentElement) {
    menuObserver.observe(document.documentElement, { childList: true, subtree: true });
  }
  window.setInterval(() => {
    void reconcileUserSession();
  }, 1000);
  void reconcileUserSession();
})();
